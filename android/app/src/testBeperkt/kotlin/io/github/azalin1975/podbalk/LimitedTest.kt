package io.github.azalin1975.podbalk

import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Test

class LimitedTest {
    /** De reserveversie voor Google Play mag de verborgen functie en haar bibliotheek niet bevatten. */
    @Test fun hasNoHiddenFunction() {
        assertFalse(DirectSocket.AVAILABLE)
        assertThrows(ClassNotFoundException::class.java) { Class.forName("org.lsposed.hiddenapibypass.HiddenApiBypass") }
    }
}
