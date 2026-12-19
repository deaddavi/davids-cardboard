package com.davidscardboard.app.core

import kotlin.math.atan2
import kotlin.math.sqrt

/** Delta di orientamento della testa in radianti: imbardata positiva a destra, beccheggio positivo in alto. */
data class LookDelta(
    val yaw: Double,
    val pitch: Double,
)

/**
 * Converte l'orientamento del visore in delta incrementali per il mouse look.
 *
 * Le matrici sono 3x3 row-major che trasformano dal sistema dello schermo (X a destra,
 * Y in alto, Z verso l'utente) al sistema mondiale (Z verso l'alto). Invece di usare gli
 * angoli di Eulero di `SensorManager.getOrientation` (che vicino allo sguardo verticale
 * vanno in gimbal lock e invertono i versi), si calcola la rotazione relativa tra due
 * campioni consecutivi e la si proietta sull'asse verticale mondiale (imbardata) e
 * sull'asse destro dello schermo (beccheggio).
 */
object HeadTracking {
    fun delta(previous: FloatArray, current: FloatArray): LookDelta {
        require(previous.size == 9 && current.size == 9) { "Servono due matrici di rotazione 3x3." }

        // D = current * previous^T: rotazione nel sistema mondiale dal campione precedente a quello attuale.
        val d = FloatArray(9)
        for (r in 0..2) {
            for (c in 0..2) {
                var sum = 0f
                for (k in 0..2) sum += current[r * 3 + k] * previous[c * 3 + k]
                d[r * 3 + c] = sum
            }
        }

        // Parte antisimmetrica di D: v = sin(theta) * asse di rotazione (in coordinate mondiali).
        val vx = (d[7] - d[5]) * 0.5f
        val vy = (d[2] - d[6]) * 0.5f
        val vz = (d[3] - d[1]) * 0.5f
        val sinTheta = sqrt(vx * vx + vy * vy + vz * vz)
        val cosTheta = ((d[0] + d[4] + d[8]) - 1f) * 0.5f
        val theta = atan2(sinTheta.toDouble(), cosTheta.toDouble())
        val scale = if (sinTheta > 1e-6f) (theta / sinTheta).toFloat() else 1f
        val wx = (vx * scale).toDouble()
        val wy = (vy * scale).toDouble()
        val wz = (vz * scale).toDouble()

        // Girare la testa a destra è una rotazione negativa attorno all'asse verticale mondiale (+Z).
        val yaw = -wz
        // Alzare lo sguardo è una rotazione positiva attorno all'asse destro dello schermo (colonna 0).
        val rightX = current[0]
        val rightY = current[3]
        val rightZ = current[6]
        val pitch = wx * rightX + wy * rightY + wz * rightZ
        return LookDelta(yaw = yaw, pitch = pitch)
    }
}
