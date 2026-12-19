package com.davidscardboard.app.core

import kotlin.math.min
import kotlin.math.roundToInt

/**
 * Impostazioni del visore, sincronizzate col server PC tramite il layout SBS condiviso.
 *
 * [sbsScale] regola la grandezza dei due schermi split-screen stereo: 1.0 = metà schermo piena
 * con l'intero frame adattato, 0.5 = metà della metà, fino a 2.0 = zoom 2× con ritaglio
 * dell'immagine al centro per riempire completamente la metà di ciascun occhio.
 * [sbsDistance] sposta orizzontalmente i due schermi in modo simmetrico rispetto al centro di
 * ciascuna metà: valori positivi li allontanano (più spazio al centro), negativi li avvicinano;
 * è una frazione della larghezza di una metà schermo (range −25%…+25%).
 */
data class ViewerSettings(
    val sbsScale: Double = DEFAULT_SBS_SCALE,
    val sbsDistance: Double = DEFAULT_SBS_DISTANCE,
) {
    /** Percentuale intera (50–200) mostrata in HUD e nella scheda Visore. */
    val sbsPercent: Int get() = (sbsScale * 100.0).roundToInt()

    /** Percentuale intera con segno (−25…+25) della distanza tra gli schermi. */
    val sbsDistancePercent: Int get() = (sbsDistance * 100.0).roundToInt()

    /** Etichetta compatta con segno, es. «+10%», «−5%», «0%». */
    val sbsDistanceLabel: String
        get() {
            val percent = sbsDistancePercent
            return when {
                percent > 0 -> "+$percent%"
                percent < 0 -> "−${-percent}%"
                else -> "0%"
            }
        }

    fun withSbsScale(value: Double): ViewerSettings = copy(sbsScale = clampSbsScale(value))

    /** Incrementa o decrementa la scala di [steps] passi da 5 punti percentuali. */
    fun adjustedSbsScale(steps: Int): ViewerSettings = withSbsScale(sbsScale + steps * SBS_SCALE_STEP)

    fun withSbsDistance(value: Double): ViewerSettings = copy(sbsDistance = clampSbsDistance(value))

    /** Incrementa o decrementa la distanza tra gli schermi di [steps] passi da 5 punti percentuali. */
    fun adjustedSbsDistance(steps: Int): ViewerSettings =
        withSbsDistance(sbsDistance + steps * SBS_DISTANCE_STEP)

    companion object {
        const val MIN_SBS_SCALE = 0.5
        const val MAX_SBS_SCALE = 2.0
        const val DEFAULT_SBS_SCALE = 1.0
        const val SBS_SCALE_STEP = 0.05
        const val SBS_PERCENT_STEP = 5
        const val MIN_SBS_PERCENT = 50
        const val MAX_SBS_PERCENT = 200
        const val DEFAULT_SBS_PERCENT = 100

        const val MIN_SBS_DISTANCE = -0.25
        const val MAX_SBS_DISTANCE = 0.25
        const val DEFAULT_SBS_DISTANCE = 0.0
        const val SBS_DISTANCE_STEP = 0.05
        const val SBS_DISTANCE_PERCENT_STEP = 5
        const val MIN_SBS_DISTANCE_PERCENT = -25
        const val MAX_SBS_DISTANCE_PERCENT = 25

        /**
         * Limita la scala all'intervallo 50%–200% e la aggancia alla griglia dell'1%,
         * così slider, HUD e preferenze ragionano sempre sugli stessi valori.
         */
        fun clampSbsScale(value: Double): Double {
            if (!value.isFinite()) return DEFAULT_SBS_SCALE
            val clamped = value.coerceIn(MIN_SBS_SCALE, MAX_SBS_SCALE)
            return (clamped * 100.0).roundToInt() / 100.0
        }

        /**
         * Limita la distanza all'intervallo −25%…+25% e la aggancia alla griglia dell'1%.
         * Un valore non valido (NaN/infinito) torna alla posizione centrata predefinita.
         */
        fun clampSbsDistance(value: Double): Double {
            if (!value.isFinite()) return DEFAULT_SBS_DISTANCE
            val clamped = value.coerceIn(MIN_SBS_DISTANCE, MAX_SBS_DISTANCE)
            val snapped = (clamped * 100.0).roundToInt() / 100.0
            return if (snapped == 0.0) 0.0 else snapped
        }
    }
}

/** Rettangolo (in pixel del canvas) in cui disegnare il flusso di un occhio. */
data class SbsEyeRect(
    val left: Float,
    val top: Float,
    val width: Float,
    val height: Float,
)

object SbsLayout {
    /**
     * Calcola l'area dello schermo per l'occhio [eyeIndex] (0 = sinistro, 1 = destro):
     * centrata nella propria metà del canvas, scalata proporzionalmente su entrambi gli assi
     * e spostata orizzontalmente di [distance] (frazione della larghezza di una metà).
     * Sotto il 100% l'area è più piccola della metà; sopra il 100% è più grande e il Canvas la
     * ritaglia sulla metà dell'occhio, ottenendo uno zoom con crop centrale che riempie lo schermo.
     */
    fun eyeRect(
        totalWidth: Float,
        totalHeight: Float,
        eyeIndex: Int,
        scale: Double,
        distance: Double = 0.0,
    ): SbsEyeRect {
        if (totalWidth <= 0f || totalHeight <= 0f) return SbsEyeRect(0f, 0f, 0f, 0f)
        val half = totalWidth / 2f
        val factor = ViewerSettings.clampSbsScale(scale).toFloat()
        val width = half * factor
        val height = totalHeight * factor
        val shift = ViewerSettings.clampSbsDistance(distance).toFloat() * half
        val baseCenterX = if (eyeIndex == 0) half / 2f else half * 1.5f
        val centerX = if (eyeIndex == 0) baseCenterX - shift else baseCenterX + shift
        val left = centerX - width / 2f
        val top = (totalHeight - height) / 2f
        return SbsEyeRect(left = left, top = top, width = width, height = height)
    }

    /**
     * Adatta un'immagine [contentWidth]×[contentHeight] (il frame del PC) dentro [area] (la
     * porzione riservata a un occhio) preservandone le proporzioni e centrandola.
     * Sotto il 100% l'area è più piccola della metà e l'intero schermo del PC resta visibile
     * (eventuali bande nere riempiono lo spazio). Sopra il 100% l'area è più grande della metà:
     * il ritaglio sulla metà dell'occhio (operazione del Canvas) mostra solo la parte centrale
     * ingrandita, riempiendo completamente i due lati del display SBS.
     */
    fun fitRect(contentWidth: Int, contentHeight: Int, area: SbsEyeRect): SbsEyeRect {
        if (contentWidth <= 0 || contentHeight <= 0 || area.width <= 0f || area.height <= 0f) {
            return SbsEyeRect(0f, 0f, 0f, 0f)
        }
        val contentW = contentWidth.toFloat()
        val contentH = contentHeight.toFloat()
        val factor = min(area.width / contentW, area.height / contentH)
        val width = contentW * factor
        val height = contentH * factor
        return SbsEyeRect(
            left = area.left + (area.width - width) / 2f,
            top = area.top + (area.height - height) / 2f,
            width = width,
            height = height,
        )
    }
}
