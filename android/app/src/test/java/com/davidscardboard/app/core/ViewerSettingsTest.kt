package com.davidscardboard.app.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class ViewerSettingsTest {
    @Test
    fun defaultSettingsAreFullSize() {
        val settings = ViewerSettings()
        assertEquals(1.0, settings.sbsScale, 0.0)
        assertEquals(100, settings.sbsPercent)
        assertEquals(0.5, ViewerSettings.MIN_SBS_SCALE, 0.0)
        assertEquals(2.0, ViewerSettings.MAX_SBS_SCALE, 0.0)
        assertEquals(50, ViewerSettings.MIN_SBS_PERCENT)
        assertEquals(200, ViewerSettings.MAX_SBS_PERCENT)
        assertEquals(0.0, settings.sbsDistance, 0.0)
        assertEquals(0, settings.sbsDistancePercent)
        assertEquals("0%", settings.sbsDistanceLabel)
        assertEquals(-0.25, ViewerSettings.MIN_SBS_DISTANCE, 0.0)
        assertEquals(0.25, ViewerSettings.MAX_SBS_DISTANCE, 0.0)
        assertEquals(-25, ViewerSettings.MIN_SBS_DISTANCE_PERCENT)
        assertEquals(25, ViewerSettings.MAX_SBS_DISTANCE_PERCENT)
    }

    @Test
    fun clampLimitsScaleAndSnapsToWholePercent() {
        assertEquals(0.5, ViewerSettings.clampSbsScale(0.1), 0.0)
        assertEquals(0.5, ViewerSettings.clampSbsScale(-2.0), 0.0)
        assertEquals(1.4, ViewerSettings.clampSbsScale(1.4), 0.0)
        assertEquals(2.0, ViewerSettings.clampSbsScale(2.6), 0.0)
        assertEquals(2.0, ViewerSettings.clampSbsScale(200.0), 0.0)
        assertEquals(1.0, ViewerSettings.clampSbsScale(Double.NaN), 0.0)
        assertEquals(1.0, ViewerSettings.clampSbsScale(Double.POSITIVE_INFINITY), 0.0)
        assertEquals(0.73, ViewerSettings.clampSbsScale(0.734), 0.0)
        assertEquals(0.75, ViewerSettings().withSbsScale(0.749).sbsScale, 0.0)
        assertEquals(75, ViewerSettings().withSbsScale(0.749).sbsPercent)
        assertEquals(175, ViewerSettings().withSbsScale(1.746).sbsPercent)
    }

    @Test
    fun adjustmentsUseFivePercentStepsAndStayInRange() {
        val full = ViewerSettings()
        assertEquals(95, full.adjustedSbsScale(-1).sbsPercent)
        assertEquals(105, full.adjustedSbsScale(1).sbsPercent)
        assertEquals(125, full.adjustedSbsScale(5).sbsPercent)
        assertEquals(200, full.adjustedSbsScale(20).sbsPercent)
        assertEquals(200, full.adjustedSbsScale(200).sbsPercent)
        assertEquals(195, full.adjustedSbsScale(20).adjustedSbsScale(-1).sbsPercent)

        val middle = ViewerSettings().withSbsScale(0.75)
        assertEquals(80, middle.adjustedSbsScale(1).sbsPercent)
        assertEquals(70, middle.adjustedSbsScale(-1).sbsPercent)

        val minimum = ViewerSettings().withSbsScale(0.5)
        assertEquals(50, minimum.adjustedSbsScale(-1).sbsPercent)
        assertEquals(55, minimum.adjustedSbsScale(1).sbsPercent)
    }

    @Test
    fun distanceClampsSnapsAndFallsBackToCenter() {
        assertEquals(-0.25, ViewerSettings.clampSbsDistance(-2.0), 0.0)
        assertEquals(0.25, ViewerSettings.clampSbsDistance(0.9), 0.0)
        assertEquals(0.0, ViewerSettings.clampSbsDistance(Double.NaN), 0.0)
        assertEquals(0.0, ViewerSettings.clampSbsDistance(Double.NEGATIVE_INFINITY), 0.0)
        assertEquals(0.13, ViewerSettings.clampSbsDistance(0.127), 0.0)
        assertEquals(0.0, ViewerSettings.clampSbsDistance(-0.004), 0.0)

        val shifted = ViewerSettings().withSbsDistance(0.126)
        assertEquals(0.13, shifted.sbsDistance, 0.0)
        assertEquals(13, shifted.sbsDistancePercent)
        assertEquals("+13%", shifted.sbsDistanceLabel)
        assertEquals("−5%", ViewerSettings().withSbsDistance(-0.05).sbsDistanceLabel)
        // La distanza non altera la scala e viceversa.
        assertEquals(1.0, shifted.sbsScale, 0.0)
        assertEquals(0.13, shifted.withSbsScale(0.75).sbsDistance, 0.0)
    }

    @Test
    fun distanceAdjustmentsUseFivePercentStepsAndStayInRange() {
        val centered = ViewerSettings()
        assertEquals(5, centered.adjustedSbsDistance(1).sbsDistancePercent)
        assertEquals(-5, centered.adjustedSbsDistance(-1).sbsDistancePercent)
        assertEquals(25, centered.adjustedSbsDistance(9).sbsDistancePercent)
        assertEquals(-25, centered.adjustedSbsDistance(-9).sbsDistancePercent)

        val nearMax = ViewerSettings().withSbsDistance(0.23)
        assertEquals(25, nearMax.adjustedSbsDistance(1).sbsDistancePercent)
        assertEquals(18, nearMax.adjustedSbsDistance(-1).sbsDistancePercent)
        assertEquals(0, ViewerSettings().withSbsScale(0.8).adjustedSbsDistance(0).sbsDistancePercent)
        assertEquals(100, ViewerSettings().withSbsDistance(0.1).adjustedSbsScale(0).sbsPercent)
    }

    @Test
    fun halfPercentTiesMatchTheServerAndDashboardRounding() {
        // Il server C# usa la stessa regola (mezzi punti verso +∞) per restare sincronizzato.
        assertEquals(0.13, ViewerSettings.clampSbsDistance(0.125), 0.0)
        assertEquals(-0.12, ViewerSettings.clampSbsDistance(-0.125), 0.0)
        assertEquals(0.0, ViewerSettings.clampSbsDistance(-0.005), 0.0)
        assertEquals(-12, ViewerSettings().withSbsDistance(-0.125).sbsDistancePercent)
        assertEquals("−12%", ViewerSettings().withSbsDistance(-0.125).sbsDistanceLabel)
        assertEquals(0.63, ViewerSettings.clampSbsScale(0.625), 0.0)
        // Il double immediatamente sotto lo 0,5% deve restare a zero, come in JS e in C#.
        assertEquals(0.0, ViewerSettings.clampSbsDistance(0.0049999999999999994), 0.0)
        assertEquals(0, ViewerSettings().withSbsDistance(0.0049999999999999994).sbsDistancePercent)
    }

    @Test
    fun positiveDistanceMovesEyesOutwardAndNegativeInward() {
        val centered = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 0, scale = 0.5, distance = 0.0)
        val rightCentered = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 1, scale = 0.5, distance = 0.0)
        assertRect(centered, 250f, 250f, 500f, 500f)
        assertRect(rightCentered, 1250f, 250f, 500f, 500f)

        // +20% di una metà (1000 px) = 200 px verso l'esterno per ciascun occhio.
        val leftOut = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 0, scale = 0.5, distance = 0.2)
        val rightOut = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 1, scale = 0.5, distance = 0.2)
        assertRect(leftOut, 50f, 250f, 500f, 500f)
        assertRect(rightOut, 1450f, 250f, 500f, 500f)
        assertEquals(300f, leftOut.left + leftOut.width / 2f, 0.01f)
        assertEquals(1700f, rightOut.left + rightOut.width / 2f, 0.01f)
        assertEquals(900f, rightOut.left - (leftOut.left + leftOut.width), 0.01f)

        val leftIn = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 0, scale = 0.5, distance = -0.2)
        val rightIn = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 1, scale = 0.5, distance = -0.2)
        assertRect(leftIn, 450f, 250f, 500f, 500f)
        assertRect(rightIn, 1050f, 250f, 500f, 500f)
        assertEquals(100f, rightIn.left - (leftIn.left + leftIn.width), 0.01f)
    }

    @Test
    fun eyeRectClampsDistanceAndIgnoresInvalidValues() {
        val centered = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 0, scale = 0.75, distance = 0.0)
        val nan = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 0, scale = 0.75, distance = Double.NaN)
        val positiveInf = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 0, scale = 0.75, distance = Double.POSITIVE_INFINITY)
        assertRect(nan, centered.left, centered.top, centered.width, centered.height)
        assertRect(positiveInf, centered.left, centered.top, centered.width, centered.height)

        val maxOut = SbsLayout.eyeRect(1000f, 800f, eyeIndex = 1, scale = 0.5, distance = 9.0)
        val atMaxOut = SbsLayout.eyeRect(1000f, 800f, eyeIndex = 1, scale = 0.5, distance = 0.25)
        assertRect(maxOut, atMaxOut.left, atMaxOut.top, atMaxOut.width, atMaxOut.height)
        assertRect(atMaxOut, 750f, 200f, 250f, 400f)

        // Con scala piena e distanza massima il rettangolo esce dalla metà: il Canvas lo ritaglia.
        val fullOut = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 1, scale = 1.0, distance = 0.25)
        assertRect(fullOut, 1250f, 0f, 1000f, 1000f)
    }

    @Test
    fun eyeRectAtFullScaleFillsEachHalf() {
        val left = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 0, scale = 1.0)
        val right = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 1, scale = 1.0)

        assertRect(left, 0f, 0f, 1000f, 1000f)
        assertRect(right, 1000f, 0f, 1000f, 1000f)
    }

    @Test
    fun zoomAboveFullScaleCropsCenterToFillEachHalf() {
        // Schermo 1920x1080, occhio sinistro nella metà [0, 960] x [0, 1080].
        val eyeHalfLeft = SbsLayout.eyeRect(1920f, 1080f, eyeIndex = 0, scale = 2.0)
        val eyeHalfRight = SbsLayout.eyeRect(1920f, 1080f, eyeIndex = 1, scale = 2.0)
        assertRect(eyeHalfLeft, -480f, -540f, 1920f, 2160f)
        assertRect(eyeHalfRight, 480f, -540f, 1920f, 2160f)

        // Frame 16:9 (960x540) adattato all'area 2x: resta centrato sull'occhio e copre
        // interamente la metà del display, quindi il ritaglio del Canvas mostra solo il centro.
        val fitted = SbsLayout.fitRect(960, 540, eyeHalfLeft)
        assertEquals(1920f, fitted.width, 0.01f)
        assertEquals(1080f, fitted.height, 0.01f)
        assertEquals(-480f, fitted.left, 0.01f)
        assertEquals(0f, fitted.top, 0.01f)
        assertTrue(fitted.left <= 0f && fitted.left + fitted.width >= 960f)
        assertTrue(fitted.top <= 0f && fitted.top + fitted.height >= 1080f)
        // Il centro del frame coincide col centro della metà dell'occhio.
        assertEquals(480f, fitted.left + fitted.width / 2f, 0.01f)
        assertEquals(540f, fitted.top + fitted.height / 2f, 0.01f)
        // Visibile dopo il ritaglio: 960x1080 dei 1920x1080 disegnati (metà in larghezza, intero in altezza).
        assertEquals(960f, minOf(fitted.left + fitted.width, 960f) - maxOf(fitted.left, 0f), 0.01f)
        assertEquals(1080f, minOf(fitted.top + fitted.height, 1080f) - maxOf(fitted.top, 0f), 0.01f)

        // Con un frame 16:10 (960x600) anche in altezza il frame copre tutta la metà:
        // 800x720 di occhio, area 2x = 1600x1440, fit = 1600x1000 centrato (top = -140).
        val eyeWide = SbsLayout.eyeRect(1600f, 720f, eyeIndex = 0, scale = 1.5)
        val fittedWide = SbsLayout.fitRect(960, 600, eyeWide)
        assertEquals(1200f, eyeWide.width, 0.01f)
        assertEquals(1080f, eyeWide.height, 0.01f)
        assertEquals(1200f, fittedWide.width, 0.01f)
        assertEquals(750f, fittedWide.height, 0.01f)
        assertEquals(-200f, fittedWide.left, 0.01f)
        assertEquals(-15f, fittedWide.top, 0.01f)
        assertTrue(fittedWide.left <= 0f && fittedWide.left + fittedWide.width >= 800f)
        assertTrue(fittedWide.top <= 0f && fittedWide.top + fittedWide.height >= 720f)
    }

    @Test
    fun eyeRectScalesAroundEachEyeCenter() {
        val half = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 0, scale = 0.5)
        val right = SbsLayout.eyeRect(2000f, 1000f, eyeIndex = 1, scale = 0.5)

        assertRect(half, 250f, 250f, 500f, 500f)
        assertRect(right, 1250f, 250f, 500f, 500f)
        // Stessa dimensione per i due occhi e centri simmetrici rispetto al divisore.
        assertEquals(half.width, right.width, 0f)
        assertEquals(half.height, right.height, 0f)
        assertEquals(500f, half.left + half.width / 2f, 0f)
        assertEquals(1500f, right.left + right.width / 2f, 0f)
        assertEquals(500f, half.top + half.height / 2f, 0f)
    }

    @Test
    fun eyeRectClampsScaleAndIgnoresInvalidCanvas() {
        val clampedLow = SbsLayout.eyeRect(1000f, 800f, eyeIndex = 1, scale = 0.1)
        val atMinimum = SbsLayout.eyeRect(1000f, 800f, eyeIndex = 1, scale = 0.5)
        assertRect(clampedLow, atMinimum.left, atMinimum.top, atMinimum.width, atMinimum.height)

        val clampedHigh = SbsLayout.eyeRect(1000f, 800f, eyeIndex = 0, scale = 3.0)
        val atMaximum = SbsLayout.eyeRect(1000f, 800f, eyeIndex = 0, scale = 2.0)
        assertRect(atMaximum, -250f, -400f, 1000f, 1600f)
        assertRect(clampedHigh, atMaximum.left, atMaximum.top, atMaximum.width, atMaximum.height)

        val empty = SbsLayout.eyeRect(0f, 800f, eyeIndex = 0, scale = 1.0)
        assertRect(empty, 0f, 0f, 0f, 0f)
        val negative = SbsLayout.eyeRect(1000f, -1f, eyeIndex = 1, scale = 1.0)
        assertRect(negative, 0f, 0f, 0f, 0f)
    }

    @Test
    fun scaledEyesStayInsideCanvasAndSeparated() {
        val left = SbsLayout.eyeRect(1920f, 1080f, eyeIndex = 0, scale = 0.85)
        val right = SbsLayout.eyeRect(1920f, 1080f, eyeIndex = 1, scale = 0.85)
        assertTrue(left.left >= 0f)
        assertTrue(left.left + left.width < 1920f / 2f)
        assertTrue(right.left > 1920f / 2f)
        assertTrue(right.left + right.width <= 1920f + 0.01f)
        assertNotEquals(0f, left.top)
    }

    @Test
    fun fitRectKeepsWholeFrameVisibleWithoutCropping() {
        // Schermo del PC 16:10 (960x600) in un occhio 800x720: si adatta in larghezza, bande sopra e sotto.
        val eye = SbsEyeRect(0f, 0f, 800f, 720f)
        val fit = SbsLayout.fitRect(960, 600, eye)
        assertEquals(0f, fit.left, 0.01f)
        assertEquals(800f, fit.width, 0.01f)
        assertEquals(500f, fit.height, 0.01f)
        assertEquals(110f, fit.top, 0.01f)
        assertTrue(fit.left + fit.width <= eye.left + eye.width + 0.01f)
        assertTrue(fit.top + fit.height <= eye.top + eye.height + 0.01f)

        // Area più larga del frame: si adatta in altezza e centra orizzontalmente.
        val wide = SbsEyeRect(1000f, 100f, 1000f, 500f)
        val fitWide = SbsLayout.fitRect(960, 600, wide)
        assertEquals(800f, fitWide.width, 0.01f)
        assertEquals(500f, fitWide.height, 0.01f)
        assertEquals(1100f, fitWide.left, 0.01f)
        assertEquals(100f, fitWide.top, 0.01f)

        // Stesse proporzioni dell'area: riempie tutto senza bande.
        val exact = SbsLayout.fitRect(960, 600, SbsEyeRect(0f, 0f, 800f, 500f))
        assertRect(exact, 0f, 0f, 800f, 500f)
    }

    @Test
    fun fitRectIgnoresInvalidInputs() {
        assertRect(SbsLayout.fitRect(0, 600, SbsEyeRect(0f, 0f, 800f, 720f)), 0f, 0f, 0f, 0f)
        assertRect(SbsLayout.fitRect(960, -1, SbsEyeRect(0f, 0f, 800f, 720f)), 0f, 0f, 0f, 0f)
        assertRect(SbsLayout.fitRect(960, 600, SbsEyeRect(0f, 0f, 0f, 720f)), 0f, 0f, 0f, 0f)
    }

    private fun assertRect(rect: SbsEyeRect, left: Float, top: Float, width: Float, height: Float) {
        assertEquals(left, rect.left, 0.01f)
        assertEquals(top, rect.top, 0.01f)
        assertEquals(width, rect.width, 0.01f)
        assertEquals(height, rect.height, 0.01f)
    }
}
