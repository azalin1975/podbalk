package io.github.azalin1975.podbalk

import android.annotation.SuppressLint
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothSocket
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.media.AudioAttributes
import android.media.AudioDeviceInfo
import android.media.AudioFocusRequest
import android.media.AudioManager
import android.media.AudioPlaybackConfiguration
import android.os.Build
import android.os.SystemClock
import android.util.Log
import android.view.KeyEvent
import androidx.core.content.IntentCompat
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import java.io.IOException

/**
 * Houdt de rechtstreekse verbinding open zolang de AirPods met deze telefoon verbonden zijn.
 * Nodig voor de geluidsmodi en om het geluid te dempen als de drager praat.
 */
@SuppressLint("NotificationPermission")   // de beperkte versie draait deze dienst niet; de andere hebben het recht
class PodService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var connection: Job? = null
    @Volatile private var socket: BluetoothSocket? = null
    private var link: AudioLink? = null
    private lateinit var audio: AudioManager
    private val focus = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT_MAY_DUCK)
        .setAudioAttributes(AudioAttributes.Builder()
            .setUsage(AudioAttributes.USAGE_ASSISTANCE_SONIFICATION)
            .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
        .setOnAudioFocusChangeListener { }
        .build()

    private val ears = Channel<Int>(Channel.CONFLATED)   // alleen de nieuwste stand telt
    private val usage = UsageMeter()
    @Volatile private var playing = false
    private val playback = object : AudioManager.AudioPlaybackCallback() {
        override fun onPlaybackConfigChanged(configs: List<AudioPlaybackConfiguration>) = setPlaying(configs)
    }

    /** Android geeft hier alleen spelers die nu geluid maken, zonder te zeggen van welke app ze zijn. */
    private fun setPlaying(configs: List<AudioPlaybackConfiguration>) {
        playing = configs.any { it.audioAttributes.usage in LISTENING }
        if (!playing) usage.reset()
    }

    override fun onBind(intent: Intent?) = null

    override fun onCreate() {
        super.onCreate()
        audio = getSystemService(AudioManager::class.java)
        audio.registerAudioPlaybackCallback(playback, null)
        setPlaying(audio.activePlaybackConfigurations)
        getSystemService(NotificationManager::class.java).createNotificationChannel(
            NotificationChannel(CHANNEL, getString(R.string.channel_name), NotificationManager.IMPORTANCE_LOW))
        scope.launch {
            combine(PodStore.get(this@PodService).state, Direct.state) { pods, direct ->
                listOf(pods.left, pods.right, direct.status, direct.mode)
            }.distinctUntilChanged().collect {
                getSystemService(NotificationManager::class.java).notify(NOTIFICATION, notification())
            }
        }
        scope.launch { followEars() }
        // Tijdelijk de audiofocus vragen laat Android de speler zelf dempen, en ook weer herstellen.
        scope.launch {
            Direct.state.map { it.speaking }.distinctUntilChanged().collect { speaking ->
                if (!speaking) audio.abandonAudioFocusRequest(focus)
                else if (audio.requestAudioFocus(focus) != AudioManager.AUDIOFOCUS_REQUEST_GRANTED)
                    Log.w(TAG, "Android stond dempen niet toe")
            }
        }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        startForeground(NOTIFICATION, notification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE)
        intent?.getStringExtra(EXTRA_MODE)?.let { name ->
            Direct.send(AapCommand.SetMode(NoiseMode.valueOf(name)))
        }
        val device = intent?.let {
            IntentCompat.getParcelableExtra(it, BluetoothDevice.EXTRA_DEVICE, BluetoothDevice::class.java)
        }
        if (device != null && connection?.isActive != true) {
            link?.close()
            val audioLink = AudioLink(this, device, ::closeSocket)
            link = audioLink
            connection = scope.launch { run(device, audioLink) }
        }
        if (connection == null) stopSelf()
        return START_NOT_STICKY
    }

    @SuppressLint("MissingPermission")
    private suspend fun run(device: BluetoothDevice, link: AudioLink) {
        var failures = 0
        while (scope.isActive) {
            Direct.set(Direct.State(Direct.Status.CONNECTING))
            // Nooit zelf de AirPods roepen: dat zou ze bij een ander apparaat weghalen.
            if (!link.await()) return stopSelf()
            try {
                val current = DirectSocket.create(device)
                socket = current
                current.use {
                    // Liet Android ze net los, dan was er nog geen socket om te sluiten.
                    if (!link.connected()) throw IOException("net losgelaten")
                    it.connect()
                    failures = 0
                    talk(it)
                }
            } catch (e: UnsupportedOperationException) {
                Log.w(TAG, "rechtstreeks verbinden kan niet op dit toestel", e)
                return giveUp(getString(R.string.not_supported, e.message))
            } catch (e: SecurityException) {
                return giveUp(getString(R.string.no_permission))
            } catch (e: IOException) {
                Log.i(TAG, "verbinding weg: ${e.message}")
                if (++failures >= MAX_FAILURES) return giveUp(getString(R.string.connect_failed_reason, e.message))
            }
            Direct.set(Direct.State(Direct.Status.CONNECTING))
            delay(1000L shl failures)
        }
    }

    private suspend fun talk(socket: BluetoothSocket) {
        val input = socket.inputStream
        val output = socket.outputStream
        val buffer = ByteArray(4096)
        output.write(Aap.HANDSHAKE)
        if (input.read(buffer) < 0) throw IOException("geen antwoord")
        output.write(Aap.FEATURES)
        output.write(Aap.NOTIFICATIONS)
        // Oude opdrachten niet alsnog uitvoeren
        @Suppress("ControlFlowWithEmptyBody")
        while (Direct.commands.tryReceive().isSuccess) { }
        usage.reset()
        EarPause.current.restart()
        Direct.set(Direct.State(Direct.Status.CONNECTED))
        Scanner.stopBackground(this)
        val sender = scope.launch {
            try {
                for (command in Direct.commands) {
                    output.write(command.packet)
                    Direct.sent(command)
                }
            } catch (e: IOException) {
                Log.i(TAG, "versturen mislukt: ${e.message}")   // de leeslus merkt de breuk ook
            }
        }
        try {
            while (scope.isActive) {
                val length = input.read(buffer)
                if (length < 0) throw IOException("verbroken door de AirPods")
                handle(Aap.parse(buffer.copyOf(length)) ?: continue)
            }
        } finally {
            sender.cancel()
        }
    }

    private fun handle(event: AapEvent) {
        if (event is AapEvent.Keys) return KeyExport.answer(event)
        val store = PodStore.get(this)
        if (event is AapEvent.Battery) {
            store.update(store.state.value.merge(event, System.currentTimeMillis()))
            LowBattery.check(this, event.left, event.right, event.case, exact = true)
        }
        if (event is AapEvent.Info && event.texts.getOrNull(1) in AIRPODS_5_NUMBERS)
            store.update(store.state.value.copy(model = PodState.AIRPODS_5))
        Direct.handle(event)
        if (event is AapEvent.Battery) learn(event)
        if (event is AapEvent.InEar) {
            if (event.count == 0) usage.reset()
            ears.trySend(event.count)
        }
    }

    /** Pauzeert als er een oortje uitgaat, en speelt verder als het weer in zit. */
    private suspend fun followEars() {
        val ear = EarPause.current
        for (count in ears) {
            var inEar: Int? = count
            while (inEar != null) {
                val action = ear.update(inEar, SystemClock.elapsedRealtime())
                if (!EarPause.enabled(this)) break
                when (action) {
                    EarPause.Action.NONE -> break
                    EarPause.Action.PAUSE -> {
                        if (pauseMusic()) ear.paused(SystemClock.elapsedRealtime())
                        break
                    }
                    EarPause.Action.RESUME -> {
                        if (onAirPods()) {
                            if (!musicPlaying()) press(KeyEvent.KEYCODE_MEDIA_PLAY)
                            ear.forget()
                            break
                        }
                        // Net verbonden: Android zet het geluid zo om. Tot dan niet afspelen, want dat klinkt door de luidspreker.
                        delay(1_000)
                        if (Direct.state.value.status != Direct.Status.CONNECTED) break
                        inEar = ears.tryReceive().getOrNull() ?: inEar
                    }
                }
            }
        }
    }

    /** False als er niets te pauzeren viel; dan begint er later ook niets vanzelf. */
    private suspend fun pauseMusic(): Boolean {
        if (!musicPlaying() || !onAirPods()) return false
        press(KeyEvent.KEYCODE_MEDIA_PAUSE)
        repeat(10) {   // sommige spelers laten het geluid eerst wegsterven
            delay(300)
            if (!musicPlaying()) return true
        }
        return false
    }

    private fun musicPlaying() =
        audio.activePlaybackConfigurations.any { it.audioAttributes.usage == AudioAttributes.USAGE_MEDIA }

    /** Android kan het adres deels verbergen; het einde blijft staan. */
    private fun onAirPods(): Boolean {
        val address = socket?.remoteDevice?.address?.takeLast(5) ?: return false
        val outputs = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) audio.getAudioDevicesForAttributes(MUSIC)
            else audio.getDevices(AudioManager.GET_DEVICES_OUTPUTS).toList()
        return outputs.any {
            it.type in setOf(AudioDeviceInfo.TYPE_BLUETOOTH_A2DP, AudioDeviceInfo.TYPE_BLE_HEADSET) &&
                it.address.endsWith(address, ignoreCase = true)
        }
    }

    /** Dezelfde opdracht als een knop op een koptelefoon; Android geeft hem aan de laatst gebruikte speler. */
    private fun press(key: Int) {
        for (action in listOf(KeyEvent.ACTION_DOWN, KeyEvent.ACTION_UP)) audio.dispatchMediaKeyEvent(KeyEvent(action, key))
    }

    /** Meet alleen verbruik zolang er echt geluisterd wordt. */
    private fun learn(battery: AapEvent.Battery) {
        val store = PodStore.get(this)
        val pods = store.state.value
        val direct = Direct.state.value
        val mode = direct.mode ?: return
        if (!playing || (direct.inEar ?: 0) == 0 || pods.model != PodState.AIRPODS_5) return
        val hours = usage.sample(mode, battery, SystemClock.elapsedRealtime(), pods.fullCharge(mode)) ?: return
        store.update(pods.copy(hours = pods.hours + (mode to hours)))
    }

    private fun giveUp(reason: String) {
        Direct.set(Direct.State(Direct.Status.FAILED, reason))
        Scanner.startBackground(this)
        stopSelf()
    }

    /** Onderbreekt ook een lopende connect() of read(). */
    private fun closeSocket() {
        try {
            socket?.close()
        } catch (e: IOException) {
            Log.i(TAG, "sluiten: ${e.message}")
        }
    }

    override fun onDestroy() {
        audio.unregisterAudioPlaybackCallback(playback)
        scope.cancel()
        closeSocket()
        link?.close()
        audio.abandonAudioFocusRequest(focus)
        getSystemService(NotificationManager::class.java).cancel(NOTIFICATION)
        if (Direct.state.value.status != Direct.Status.FAILED) Direct.set(Direct.State())
        super.onDestroy()
    }

    private fun notification(): Notification {
        val pods = PodStore.get(this).state.value
        val direct = Direct.state.value
        val connected = direct.status == Direct.Status.CONNECTED
        fun level(reading: Reading) = reading.level?.let { "$it%" } ?: "–"
        val builder = Notification.Builder(this, CHANNEL)
            .setSmallIcon(R.drawable.ic_pods)
            .setContentTitle("L ${level(pods.left)}  R ${level(pods.right)}")
            .setContentText(getString(
                if (connected) direct.mode?.fullName ?: R.string.connected else R.string.connecting_long))
            .setGroup(CHANNEL)   // los van de batterijmelding
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setContentIntent(PendingIntent.getActivity(
                this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE))
        if (connected) for (mode in listOf(NoiseMode.ANC, NoiseMode.TRANSPARENCY, NoiseMode.ADAPTIVE)) {
            val intent = Intent(this, PodService::class.java).putExtra(EXTRA_MODE, mode.name)
            builder.addAction(Notification.Action.Builder(null, getString(mode.label), PendingIntent.getService(
                this, mode.code, intent, PendingIntent.FLAG_IMMUTABLE)).build())
        }
        return builder.build()
    }

    companion object {
        private const val TAG = "Podbalk"
        private const val CHANNEL = "verbinding"
        private const val NOTIFICATION = 1
        private const val EXTRA_MODE = "mode"
        private const val MAX_FAILURES = 5
        private val MUSIC = AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).build()
        private val LISTENING = setOf(
            AudioAttributes.USAGE_MEDIA, AudioAttributes.USAGE_GAME, AudioAttributes.USAGE_UNKNOWN)
        private val AIRPODS_5_NUMBERS = setOf("A3439", "A3440", "A3441")

        /** False als rechtstreeks verbinden niet kan; de aanroeper valt dan terug op het signaal. */
        fun start(context: Context, device: BluetoothDevice): Boolean {
            if (!DirectSocket.AVAILABLE) return false
            return try {
                context.startForegroundService(
                    Intent(context, PodService::class.java).putExtra(BluetoothDevice.EXTRA_DEVICE, device))
                true
            } catch (e: IllegalStateException) {
                Log.w(TAG, "dienst mag niet vanaf de achtergrond starten", e)
                false
            }
        }

        fun stop(context: Context) {
            if (DirectSocket.AVAILABLE) context.stopService(Intent(context, PodService::class.java))
        }
    }
}
