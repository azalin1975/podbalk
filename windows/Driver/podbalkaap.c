/*
 * Podbalk-driver: opent het ene L2CAP-kanaal waarover AirPods hun batterij, geluidsmodi en gespreksdetectie
 * regelen (PSM 0x1001) en geeft de bytes ongewijzigd door aan de app. Windows laat dat alleen een driver doen.
 *
 * Openen van het apparaat maakt de verbinding, lezen en schrijven gaan per pakket, sluiten verbreekt haar.
 * Er kan een programma tegelijk mee werken. De driver kiest zelf adres en kanaal: een programma kan er dus
 * geen andere Bluetooth-apparaten mee bereiken. Alleen Podbalk.exe in Program Files mag hem openen; zie CallerAllowed.
 */
#include <ntifs.h>
#include <wdf.h>
#include <initguid.h>
#include <bthdef.h>
#include <bthguid.h>
#include <bthioctl.h>
#include <sdpnode.h>
#include <bthddi.h>
#include <bthsdpddi.h>

#define TAG 'klbP'
#define PSM_AAP 0x1001
#define CONNECT_TIMEOUT_S 15
#define OBJECT_NAME_INFORMATION_CLASS ((OBJECT_INFORMATION_CLASS)1)   /* ObjectNameInformation */

/* {6F0B2B0E-6C0A-4C55-9E0D-5A3B5C1F7A41}; ook in Direct.cs */
DEFINE_GUID(GUID_PODBALK_AAP, 0x6f0b2b0e, 0x6c0a, 0x4c55, 0x9e, 0x0d, 0x5a, 0x3b, 0x5c, 0x1f, 0x7a, 0x41);

enum { ChannelClosed, ChannelOpening, ChannelOpen };

typedef struct {
    WDFIOTARGET Target;
    BTH_PROFILE_DRIVER_INTERFACE Bth;
    BTH_ADDR Address;
    WDFWORKITEM Disconnect;
    struct _BRB_L2CA_CLOSE_CHANNEL *Close;   /* vooraf gemaakt: sluiten mag nooit mislukken door te weinig geheugen */
    PVOID volatile Owner;           /* het bestand dat de verbinding heeft: een programma tegelijk */
    volatile LONG State;            /* ChannelClosed, ChannelOpening of ChannelOpen */
    volatile LONG RemoteGone;       /* de AirPods verbraken de verbinding */
    L2CAP_CHANNEL_HANDLE Channel;
    ULONG OutMtu;
} DEVICE, *PDEVICE;
WDF_DECLARE_CONTEXT_TYPE_WITH_NAME(DEVICE, GetDevice)

/* Bij elk verzoek hoort ruimte voor een Bluetooth-opdracht. */
typedef struct { struct _BRB_L2CA_ACL_TRANSFER Brb; } TRANSFER, *PTRANSFER;
WDF_DECLARE_CONTEXT_TYPE_WITH_NAME(TRANSFER, GetTransfer)

DRIVER_INITIALIZE DriverEntry;
EVT_WDF_DRIVER_DEVICE_ADD OnDeviceAdd;
EVT_WDF_DEVICE_SELF_MANAGED_IO_INIT OnStart;
EVT_WDF_DEVICE_CONTEXT_DESTROY OnDestroy;
EVT_WDF_DEVICE_FILE_CREATE OnOpen;
EVT_WDF_FILE_CLEANUP OnCleanup;
EVT_WDF_FILE_CLOSE OnClose;
EVT_WDF_IO_QUEUE_IO_READ OnRead;
EVT_WDF_IO_QUEUE_IO_WRITE OnWrite;
EVT_WDF_IO_QUEUE_IO_STOP OnStop;
EVT_WDF_REQUEST_COMPLETION_ROUTINE OnTransferred;
EVT_WDF_WORKITEM OnDisconnect;
static BOOLEAN CallerAllowed(_In_ WDFREQUEST Request);

#ifdef ALLOC_PRAGMA
#pragma alloc_text(INIT, DriverEntry)
#pragma alloc_text(PAGE, OnDeviceAdd)
#pragma alloc_text(PAGE, CallerAllowed)
#pragma alloc_text(PAGE, OnOpen)
#pragma alloc_text(PAGE, OnCleanup)
#pragma alloc_text(PAGE, OnDisconnect)
#endif

NTSTATUS DriverEntry(_In_ PDRIVER_OBJECT Driver, _In_ PUNICODE_STRING RegistryPath)
{
    WDF_DRIVER_CONFIG config;
    WDF_DRIVER_CONFIG_INIT(&config, OnDeviceAdd);
    config.DriverPoolTag = TAG;
    return WdfDriverCreate(Driver, RegistryPath, WDF_NO_OBJECT_ATTRIBUTES, &config, WDF_NO_HANDLE);
}

NTSTATUS OnDeviceAdd(_In_ WDFDRIVER Driver, _Inout_ PWDFDEVICE_INIT Init)
{
    NTSTATUS status;
    WDFDEVICE device;
    PDEVICE context;
    WDF_PNPPOWER_EVENT_CALLBACKS power;
    WDF_FILEOBJECT_CONFIG file;
    WDF_OBJECT_ATTRIBUTES attributes;
    WDF_IO_QUEUE_CONFIG queue;
    WDF_WORKITEM_CONFIG work;

    UNREFERENCED_PARAMETER(Driver);
    PAGED_CODE();

    WDF_PNPPOWER_EVENT_CALLBACKS_INIT(&power);
    power.EvtDeviceSelfManagedIoInit = OnStart;
    WdfDeviceInitSetPnpPowerEventCallbacks(Init, &power);

    WDF_FILEOBJECT_CONFIG_INIT(&file, OnOpen, OnClose, OnCleanup);
    WdfDeviceInitSetFileObjectConfig(Init, &file, WDF_NO_OBJECT_ATTRIBUTES);

    WDF_OBJECT_ATTRIBUTES_INIT_CONTEXT_TYPE(&attributes, TRANSFER);
    WdfDeviceInitSetRequestAttributes(Init, &attributes);

    WDF_OBJECT_ATTRIBUTES_INIT_CONTEXT_TYPE(&attributes, DEVICE);
    attributes.EvtDestroyCallback = OnDestroy;
    status = WdfDeviceCreate(&Init, &attributes, &device);
    if (!NT_SUCCESS(status)) return status;
    context = GetDevice(device);
    context->Target = WdfDeviceGetIoTarget(device);

    status = WdfFdoQueryForInterface(device, &GUID_BTHDDI_PROFILE_DRIVER_INTERFACE, (PINTERFACE)&context->Bth,
        sizeof(context->Bth), BTHDDI_PROFILE_DRIVER_INTERFACE_VERSION_FOR_QI, NULL);
    if (!NT_SUCCESS(status)) return status;

    context->Close = (struct _BRB_L2CA_CLOSE_CHANNEL *)context->Bth.BthAllocateBrb(BRB_L2CA_CLOSE_CHANNEL, TAG);
    if (context->Close == NULL) return STATUS_INSUFFICIENT_RESOURCES;

    WDF_WORKITEM_CONFIG_INIT(&work, OnDisconnect);
    WDF_OBJECT_ATTRIBUTES_INIT(&attributes);
    attributes.ParentObject = device;
    status = WdfWorkItemCreate(&work, &attributes, &context->Disconnect);
    if (!NT_SUCCESS(status)) return status;

    WDF_IO_QUEUE_CONFIG_INIT_DEFAULT_QUEUE(&queue, WdfIoQueueDispatchParallel);
    queue.EvtIoRead = OnRead;
    queue.EvtIoWrite = OnWrite;
    queue.EvtIoStop = OnStop;
    status = WdfIoQueueCreate(device, &queue, WDF_NO_OBJECT_ATTRIBUTES, WDF_NO_HANDLE);
    if (!NT_SUCCESS(status)) return status;

    return WdfDeviceCreateDeviceInterface(device, &GUID_PODBALK_AAP, NULL);
}

VOID OnDestroy(_In_ WDFOBJECT Object)
{
    PDEVICE context = GetDevice(Object);
    if (context->Close != NULL) context->Bth.BthFreeBrb((PBRB)context->Close);
}

/* Vraagt bij Windows op bij welke AirPods dit apparaat hoort. */
NTSTATUS OnStart(_In_ WDFDEVICE Device)
{
    PDEVICE context = GetDevice(Device);
    BTH_DEVICE_INFO info;
    WDF_MEMORY_DESCRIPTOR output;
    NTSTATUS status;

    RtlZeroMemory(&info, sizeof(info));
    WDF_MEMORY_DESCRIPTOR_INIT_BUFFER(&output, &info, sizeof(info));
    status = WdfIoTargetSendInternalIoctlSynchronously(context->Target, NULL, IOCTL_INTERNAL_BTHENUM_GET_DEVINFO,
        NULL, &output, NULL, NULL);
    if (NT_SUCCESS(status)) context->Address = info.address;
    return status;
}

/* Seconds 0: wachten tot Windows klaar is. */
static NTSTATUS SendBrb(_In_ PDEVICE Context, _In_ PBRB Brb, _In_ ULONG Size, _In_ LONGLONG Seconds)
{
    WDF_MEMORY_DESCRIPTOR brb;
    WDF_REQUEST_SEND_OPTIONS options;

    WDF_MEMORY_DESCRIPTOR_INIT_BUFFER(&brb, Brb, Size);
    WDF_REQUEST_SEND_OPTIONS_INIT(&options, 0);
    if (Seconds > 0) WDF_REQUEST_SEND_OPTIONS_SET_TIMEOUT(&options, WDF_REL_TIMEOUT_IN_SEC(Seconds));
    return WdfIoTargetSendInternalIoctlOthersSynchronously(Context->Target, NULL, IOCTL_INTERNAL_BTH_SUBMIT_BRB,
        &brb, NULL, NULL, &options, NULL);
}

/* Sluit het kanaal precies een keer, wie er ook als eerste om vraagt. Lopende lees- en schrijfacties eindigen dan. */
static VOID CloseChannel(_In_ PDEVICE Context)
{
    if (InterlockedCompareExchange(&Context->State, ChannelClosed, ChannelOpen) != ChannelOpen) return;
    Context->Bth.BthReuseBrb((PBRB)Context->Close, BRB_L2CA_CLOSE_CHANNEL);
    Context->Close->BtAddress = Context->Address;
    Context->Close->ChannelHandle = Context->Channel;
    (VOID)SendBrb(Context, (PBRB)Context->Close, sizeof(*Context->Close), 0);
}

VOID OnDisconnect(_In_ WDFWORKITEM WorkItem)
{
    PAGED_CODE();
    CloseChannel(GetDevice(WdfWorkItemGetParentObject(WorkItem)));
}

/* Windows meldt hier dat de AirPods de verbinding verbraken. Dat kan op een moment waarop wachten niet mag. */
static VOID OnIndication(_In_ PVOID Context, _In_ INDICATION_CODE Indication, _In_ PINDICATION_PARAMETERS Parameters)
{
    PDEVICE context = (PDEVICE)Context;

    UNREFERENCED_PARAMETER(Parameters);
    if (Indication != IndicationRemoteDisconnect) return;
    InterlockedExchange(&context->RemoteGone, TRUE);
    WdfWorkItemEnqueue(context->Disconnect);
}

static NTSTATUS OpenChannel(_In_ WDFDEVICE Device, _In_ PDEVICE Context)
{
    struct _BRB_L2CA_OPEN_CHANNEL *brb;
    NTSTATUS status;

    brb = (struct _BRB_L2CA_OPEN_CHANNEL *)Context->Bth.BthAllocateBrb(BRB_L2CA_OPEN_CHANNEL, TAG);
    if (brb == NULL) return STATUS_INSUFFICIENT_RESOURCES;

    InterlockedExchange(&Context->RemoteGone, FALSE);
    InterlockedExchange(&Context->State, ChannelOpening);
    brb->BtAddress = Context->Address;
    brb->Psm = PSM_AAP;
    /* Over dit kanaal gaan ook de sleutels van de AirPods. */
    brb->ChannelFlags = CF_ROLE_EITHER | CF_LINK_ENCRYPTED;
    brb->ConfigOut.Flags = CFG_MTU;
    brb->ConfigOut.Mtu.Max = L2CAP_DEFAULT_MTU;
    brb->ConfigOut.Mtu.Min = L2CAP_MIN_MTU;
    brb->ConfigOut.Mtu.Preferred = L2CAP_DEFAULT_MTU;
    brb->ConfigIn.Flags = CFG_MTU;
    brb->ConfigIn.Mtu.Max = L2CAP_DEFAULT_MTU;
    brb->ConfigIn.Mtu.Min = L2CAP_MIN_MTU;
    brb->ConfigIn.Mtu.Preferred = L2CAP_DEFAULT_MTU;
    brb->CallbackFlags = CALLBACK_DISCONNECT;
    brb->Callback = &OnIndication;
    brb->CallbackContext = Context;
    brb->ReferenceObject = WdfDeviceWdmGetDeviceObject(Device);
    brb->IncomingQueueDepth = 50;

    status = SendBrb(Context, (PBRB)brb, sizeof(*brb), CONNECT_TIMEOUT_S);
    if (NT_SUCCESS(status)) {
        Context->Channel = brb->ChannelHandle;
        Context->OutMtu = brb->OutResults.Params.Mtu;
        InterlockedExchange(&Context->State, ChannelOpen);
        /* Verbraken de AirPods haar al tijdens het openen, dan vond OnDisconnect nog geen open kanaal. */
        if (InterlockedCompareExchange(&Context->RemoteGone, FALSE, FALSE)) {
            CloseChannel(Context);
            status = STATUS_CONNECTION_DISCONNECTED;
        }
    } else {
        InterlockedExchange(&Context->State, ChannelClosed);
    }
    Context->Bth.BthFreeBrb((PBRB)brb);
    return status;
}

typedef struct {
    WCHAR Path[512];
    union { OBJECT_NAME_INFORMATION Name; UCHAR Space[1024]; } Real;
} NAMES;

/*
 * Vergelijkt het programma dat om toegang vraagt met Podbalk.exe in Program Files. Alleen beheerders kunnen dat bestand,
 * en de plek van Program Files in het register, veranderen. We zoeken via GLOBAL??, want een gebruiker kan C: voor zichzelf omleggen.
 */
static BOOLEAN CallerAllowed(_In_ WDFREQUEST Request)
{
    DECLARE_CONST_UNICODE_STRING(valueName, L"ProgramFilesDir");
    DECLARE_CONST_UNICODE_STRING(keyName, L"\\Registry\\Machine\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion");
    PEPROCESS process = IoGetRequestorProcess(WdfRequestWdmGetIrp(Request));
    PUNICODE_STRING caller = NULL;
    UNICODE_STRING program, path;
    WDFKEY key = NULL;
    WDFSTRING value = NULL;
    HANDLE file = NULL;
    OBJECT_ATTRIBUTES attributes;
    IO_STATUS_BLOCK io;
    ULONG length;
    NAMES *names;
    BOOLEAN allowed = FALSE;
    NTSTATUS status;

    PAGED_CODE();
    if (process == NULL) return FALSE;
    names = (NAMES *)ExAllocatePool2(POOL_FLAG_PAGED, sizeof(*names), TAG);
    if (names == NULL) return FALSE;

    status = SeLocateProcessImageName(process, &caller);
    if (NT_SUCCESS(status))
        status = WdfRegistryOpenKey(NULL, &keyName, KEY_READ, WDF_NO_OBJECT_ATTRIBUTES, &key);
    if (NT_SUCCESS(status)) status = WdfStringCreate(NULL, WDF_NO_OBJECT_ATTRIBUTES, &value);
    if (NT_SUCCESS(status)) status = WdfRegistryQueryString(key, &valueName, value);
    if (NT_SUCCESS(status)) {
        WdfStringGetUnicodeString(value, &program);
        RtlInitEmptyUnicodeString(&path, names->Path, sizeof(names->Path));
        status = RtlAppendUnicodeToString(&path, L"\\GLOBAL??\\");
        if (NT_SUCCESS(status)) status = RtlAppendUnicodeStringToString(&path, &program);
        if (NT_SUCCESS(status)) status = RtlAppendUnicodeToString(&path, L"\\Podbalk\\Podbalk.exe");   /* ook in DriverSetup.cs */
    }
    if (NT_SUCCESS(status)) {
        InitializeObjectAttributes(&attributes, &path, OBJ_KERNEL_HANDLE | OBJ_CASE_INSENSITIVE, NULL, NULL);
        status = ZwOpenFile(&file, FILE_READ_ATTRIBUTES | SYNCHRONIZE, &attributes, &io,
            FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, FILE_NON_DIRECTORY_FILE | FILE_SYNCHRONOUS_IO_NONALERT);
    }
    if (NT_SUCCESS(status)) {
        status = ZwQueryObject(file, OBJECT_NAME_INFORMATION_CLASS, &names->Real, sizeof(names->Real), &length);
        allowed = NT_SUCCESS(status) && RtlEqualUnicodeString(&names->Real.Name.Name, caller, TRUE);
        ZwClose(file);
    }
    if (value != NULL) WdfObjectDelete(value);
    if (key != NULL) WdfRegistryClose(key);
    if (caller != NULL) ExFreePool(caller);
    ExFreePoolWithTag(names, TAG);
    return allowed;
}

VOID OnOpen(_In_ WDFDEVICE Device, _In_ WDFREQUEST Request, _In_ WDFFILEOBJECT File)
{
    PDEVICE context = GetDevice(Device);
    NTSTATUS status;

    PAGED_CODE();
    if (!CallerAllowed(Request)) {
        WdfRequestComplete(Request, STATUS_ACCESS_DENIED);
        return;
    }
    if (InterlockedCompareExchangePointer(&context->Owner, File, NULL) != NULL) {
        WdfRequestComplete(Request, STATUS_SHARING_VIOLATION);
        return;
    }
    status = OpenChannel(Device, context);
    if (!NT_SUCCESS(status)) {
        /* Na een mislukte poging roept Windows OnCleanup en OnClose niet aan. */
        WdfWorkItemFlush(context->Disconnect);
        InterlockedExchangePointer(&context->Owner, NULL);
    }
    WdfRequestComplete(Request, status);
}

VOID OnCleanup(_In_ WDFFILEOBJECT File)
{
    PDEVICE context = GetDevice(WdfFileObjectGetDevice(File));

    PAGED_CODE();
    if (context->Owner != File) return;
    CloseChannel(context);
    WdfWorkItemFlush(context->Disconnect);
}

/* Komt pas als alle lees- en schrijfacties klaar zijn; daarna mag een volgend programma. */
VOID OnClose(_In_ WDFFILEOBJECT File)
{
    InterlockedCompareExchangePointer(&GetDevice(WdfFileObjectGetDevice(File))->Owner, NULL, File);
}

static VOID Transfer(_In_ WDFDEVICE Device, _In_ WDFREQUEST Request, _In_ PVOID Buffer, _In_ size_t Size, _In_ ULONG Flags)
{
    PDEVICE context = GetDevice(Device);
    struct _BRB_L2CA_ACL_TRANSFER *brb = &GetTransfer(Request)->Brb;
    WDF_OBJECT_ATTRIBUTES attributes;
    WDFMEMORY memory;
    NTSTATUS status;

    if (InterlockedCompareExchange(&context->State, ChannelOpen, ChannelOpen) != ChannelOpen) {
        WdfRequestComplete(Request, STATUS_DEVICE_NOT_CONNECTED);
        return;
    }
    context->Bth.BthInitializeBrb((PBRB)brb, BRB_L2CA_ACL_TRANSFER);
    brb->BtAddress = context->Address;
    brb->ChannelHandle = context->Channel;
    brb->TransferFlags = Flags;
    brb->Buffer = Buffer;
    brb->BufferMDL = NULL;
    brb->BufferSize = (ULONG)Size;

    WDF_OBJECT_ATTRIBUTES_INIT(&attributes);
    attributes.ParentObject = Request;
    status = WdfMemoryCreatePreallocated(&attributes, brb, sizeof(*brb), &memory);
    if (NT_SUCCESS(status))
        status = WdfIoTargetFormatRequestForInternalIoctlOthers(context->Target, Request, IOCTL_INTERNAL_BTH_SUBMIT_BRB,
            memory, NULL, NULL, NULL, NULL, NULL);
    if (NT_SUCCESS(status)) {
        WdfRequestSetCompletionRoutine(Request, OnTransferred, NULL);
        if (WdfRequestSend(Request, context->Target, WDF_NO_SEND_OPTIONS)) return;
        status = WdfRequestGetStatus(Request);
    }
    WdfRequestComplete(Request, status);
}

VOID OnTransferred(_In_ WDFREQUEST Request, _In_ WDFIOTARGET Target, _In_ PWDF_REQUEST_COMPLETION_PARAMS Params,
    _In_ WDFCONTEXT Context)
{
    NTSTATUS status = Params->IoStatus.Status;

    UNREFERENCED_PARAMETER(Target);
    UNREFERENCED_PARAMETER(Context);
    WdfRequestCompleteWithInformation(Request, status, NT_SUCCESS(status) ? GetTransfer(Request)->Brb.BufferSize : 0);
}

VOID OnRead(_In_ WDFQUEUE Queue, _In_ WDFREQUEST Request, _In_ size_t Length)
{
    PVOID buffer;
    size_t size;
    NTSTATUS status;

    UNREFERENCED_PARAMETER(Length);
    status = WdfRequestRetrieveOutputBuffer(Request, 1, &buffer, &size);
    if (NT_SUCCESS(status) && size > MAXUSHORT) status = STATUS_INVALID_BUFFER_SIZE;
    if (NT_SUCCESS(status))
        Transfer(WdfIoQueueGetDevice(Queue), Request, buffer, size, ACL_TRANSFER_DIRECTION_IN | ACL_SHORT_TRANSFER_OK);
    else
        WdfRequestComplete(Request, status);
}

VOID OnWrite(_In_ WDFQUEUE Queue, _In_ WDFREQUEST Request, _In_ size_t Length)
{
    WDFDEVICE device = WdfIoQueueGetDevice(Queue);
    PVOID buffer;
    size_t size;
    NTSTATUS status;

    UNREFERENCED_PARAMETER(Length);
    status = WdfRequestRetrieveInputBuffer(Request, 1, &buffer, &size);
    if (NT_SUCCESS(status) && size > GetDevice(device)->OutMtu) status = STATUS_INVALID_BUFFER_SIZE;
    if (NT_SUCCESS(status))
        Transfer(device, Request, buffer, size, ACL_TRANSFER_DIRECTION_OUT);
    else
        WdfRequestComplete(Request, status);
}

/* Bij slaapstand of verwijderen mag een wachtende leesactie Windows niet ophouden. */
VOID OnStop(_In_ WDFQUEUE Queue, _In_ WDFREQUEST Request, _In_ ULONG Flags)
{
    UNREFERENCED_PARAMETER(Queue);
    if (Flags & WdfRequestStopActionSuspend)
        WdfRequestStopAcknowledge(Request, FALSE);
    else if (Flags & WdfRequestStopActionPurge)
        WdfRequestCancelSentRequest(Request);
}
