package io.github.azalin1975.podbalk

import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

/** Stand van de rechtstreekse verbinding, gedeeld tussen dienst, scherm en melding. */
object Direct {
    enum class Status { IDLE, CONNECTING, CONNECTED, FAILED }

    data class State(
        val status: Status = Status.IDLE,
        val error: String? = null,
        val mode: NoiseMode? = null,
        val conversation: Boolean = false,
        val adaptiveLevel: Int? = null,
        val inEar: Int? = null,
        val speaking: Boolean = false,
        /** Tekstbron van het label en de waarde. */
        val info: List<Pair<Int, String>> = emptyList(),
    )

    private val mutable = MutableStateFlow(State())
    val state: StateFlow<State> = mutable.asStateFlow()

    val commands = Channel<AapCommand>(8, BufferOverflow.DROP_OLDEST)

    fun send(command: AapCommand) {
        if (state.value.status == Status.CONNECTED) commands.trySend(command)
    }

    fun set(new: State) { mutable.value = new }

    /** Een moduswissel bevestigen de AirPods zelf; de andere twee niet (getest op AirPods 5). */
    fun sent(command: AapCommand) = mutable.update {
        when (command) {
            is AapCommand.SetMode, AapCommand.RequestKeys -> it
            is AapCommand.SetConversation -> it.copy(conversation = command.on)
            is AapCommand.SetAdaptiveLevel -> it.copy(adaptiveLevel = command.level)
        }
    }

    fun handle(event: AapEvent) = mutable.update {
        when (event) {
            is AapEvent.Mode -> it.copy(mode = event.mode)
            is AapEvent.Conversation -> it.copy(conversation = event.on)
            is AapEvent.AdaptiveLevel -> it.copy(adaptiveLevel = event.level)
            is AapEvent.InEar -> it.copy(inEar = event.count)
            is AapEvent.Speech -> it.copy(speaking = event.speaking)
            is AapEvent.Info -> it.copy(info = listOf(
                R.string.model_number to 1, R.string.firmware to 4, R.string.serial to 3,
                R.string.serial_left to 8, R.string.serial_right to 9,
            ).mapNotNull { (name, index) ->
                event.texts.getOrNull(index)?.takeIf(String::isNotBlank)?.let { text -> name to text }
            })
            is AapEvent.Battery, is AapEvent.Keys -> it
        }
    }
}
