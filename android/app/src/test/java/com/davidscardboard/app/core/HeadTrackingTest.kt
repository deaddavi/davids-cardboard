package com.davidscardboard.app.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.cos
import kotlin.math.sin

class HeadTrackingTest {
    // Posa di riferimento: visore in orizzontale, X a destra (est), Y in alto (su), Z verso l'utente (sud).
    private val base = floatArrayOf(
        1f, 0f, 0f,
        0f, 0f, -1f,
        0f, 1f, 0f,
    )

    @Test
    fun lookingRightGivesPositiveYawOnly() {
        val right = multiply(rotationZ(-Math.PI / 2), base)
        val delta = HeadTracking.delta(base, right)
        assertEquals(Math.PI / 2, delta.yaw, 1e-4)
        assertEquals(0.0, delta.pitch, 1e-4)

        val left = multiply(rotationZ(Math.PI / 2), base)
        val deltaLeft = HeadTracking.delta(base, left)
        assertEquals(-Math.PI / 2, deltaLeft.yaw, 1e-4)
        assertEquals(0.0, deltaLeft.pitch, 1e-4)
    }

    @Test
    fun lookingUpAndDownHaveExpectedSigns() {
        val up = multiply(rotationX(Math.toRadians(30.0)), base)
        val deltaUp = HeadTracking.delta(base, up)
        assertEquals(0.0, deltaUp.yaw, 1e-4)
        assertEquals(Math.toRadians(30.0), deltaUp.pitch, 1e-4)

        val down = multiply(rotationX(Math.toRadians(-30.0)), base)
        val deltaDown = HeadTracking.delta(base, down)
        assertEquals(0.0, deltaDown.yaw, 1e-4)
        assertEquals(Math.toRadians(-30.0), deltaDown.pitch, 1e-4)
    }

    @Test
    fun raisingTheHeadNeverInvertsEvenPastVertical() {
        // Caso segnalato: salendo oltre lo sguardo verticale l'asse verticale si invertiva.
        val step = Math.toRadians(10.0)
        var previous = base
        var totalPitch = 0.0
        for (i in 1..18) { // fino a 180° indietro, passando per lo zenit a 90°
            val current = multiply(rotationX(step * i), base)
            val delta = HeadTracking.delta(previous, current)
            assertTrue("Passo $i: beccheggio negativo (${delta.pitch})", delta.pitch > 0.0)
            assertEquals("Passo $i: imbardata parassita", 0.0, delta.yaw, 1e-3)
            totalPitch += delta.pitch
            previous = current
        }
        assertEquals(Math.PI, totalPitch, 1e-3)
    }

    @Test
    fun tiltedUpHeadKeepsPitchAndYawDirections() {
        val up = multiply(rotationX(Math.toRadians(80.0)), base)
        // Continuando ad alzare la testa attorno al proprio asse destro (est).
        val moreUp = multiply(rotationX(Math.toRadians(10.0)), up)
        val deltaUp = HeadTracking.delta(up, moreUp)
        assertEquals(Math.toRadians(10.0), deltaUp.pitch, 1e-4)
        assertEquals(0.0, deltaUp.yaw, 1e-4)

        // Girando la testa a destra attorno all'asse verticale mondiale (+Z).
        val turnedRight = multiply(rotationZ(-Math.toRadians(15.0)), up)
        val deltaTurn = HeadTracking.delta(up, turnedRight)
        assertEquals(Math.toRadians(15.0), deltaTurn.yaw, 1e-4)
        assertEquals(0.0, deltaTurn.pitch, 1e-4)
    }

    @Test
    fun rollAroundViewAxisDoesNotMoveCursorAtLevelGaze() {
        val right = multiply(rotationZ(-Math.toRadians(20.0)), base)
        // Roll attorno all'asse ottico locale dello schermo (Z del visore), a sguardo orizzontale.
        val rolledFromRight = multiply(right, rotationZ(Math.toRadians(25.0)))
        val delta = HeadTracking.delta(right, rolledFromRight)
        assertEquals(0.0, delta.yaw, 1e-4)
        assertEquals(0.0, delta.pitch, 1e-4)
    }

    @Test
    fun smallDeltasAccumulateConsistently() {
        var previous = base
        var yaw = 0.0
        var pitch = 0.0
        for (i in 1..10) {
            val q = multiply(rotationZ(-Math.toRadians(i * 2.0)), rotationX(Math.toRadians(i * 1.5)))
            val current = multiply(q, base)
            val delta = HeadTracking.delta(previous, current)
            yaw += delta.yaw
            pitch += delta.pitch
            previous = current
        }
        assertEquals(Math.toRadians(20.0), yaw, 1e-3)
        // Il beccheggio accumulato segue l'asse destro che ruota con l'imbardata: resta positivo.
        assertTrue(pitch > 0.0)
    }

    private fun rotationX(angle: Double): FloatArray {
        val c = cos(angle).toFloat()
        val s = sin(angle).toFloat()
        return floatArrayOf(
            1f, 0f, 0f,
            0f, c, -s,
            0f, s, c,
        )
    }

    private fun rotationZ(angle: Double): FloatArray {
        val c = cos(angle).toFloat()
        val s = sin(angle).toFloat()
        return floatArrayOf(
            c, -s, 0f,
            s, c, 0f,
            0f, 0f, 1f,
        )
    }

    private fun multiply(a: FloatArray, b: FloatArray): FloatArray {
        val out = FloatArray(9)
        for (r in 0..2) {
            for (c in 0..2) {
                var sum = 0f
                for (k in 0..2) sum += a[r * 3 + k] * b[k * 3 + c]
                out[r * 3 + c] = sum
            }
        }
        return out
    }
}
