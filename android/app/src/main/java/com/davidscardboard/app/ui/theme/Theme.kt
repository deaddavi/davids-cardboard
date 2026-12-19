package com.davidscardboard.app.ui.theme

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp

// Palette: notte profonda, ciano "segnale" e lime "azione".
val Cyan = Color(0xFF3EE6FF)
val Lime = Color(0xFFB8FF3C)
val Bg = Color(0xFF060A11)
val BgElevated = Color(0xFF0B121D)
val SurfaceCard = Color(0xFF0F1928)
val SurfaceHigh = Color(0xFF17253A)
val Outline = Color(0xFF263A55)
val TextPrimary = Color(0xFFE9F2FF)
val TextMuted = Color(0xFF8CA2BC)
val Danger = Color(0xFFFF5D6E)
val Warning = Color(0xFFFFC857)

private val CardboardColorScheme = darkColorScheme(
    primary = Cyan,
    onPrimary = Color(0xFF00202B),
    primaryContainer = Color(0xFF0D3B4C),
    onPrimaryContainer = Color(0xFFBDF4FF),
    secondary = Lime,
    onSecondary = Color(0xFF142100),
    secondaryContainer = Color(0xFF24380B),
    onSecondaryContainer = Color(0xFFD9FF9E),
    tertiary = Warning,
    onTertiary = Color(0xFF2B1F00),
    background = Bg,
    onBackground = TextPrimary,
    surface = BgElevated,
    onSurface = TextPrimary,
    surfaceVariant = SurfaceHigh,
    onSurfaceVariant = TextMuted,
    surfaceContainerLowest = Bg,
    surfaceContainerLow = BgElevated,
    surfaceContainer = SurfaceCard,
    surfaceContainerHigh = SurfaceHigh,
    surfaceContainerHighest = Color(0xFF1E3049),
    outline = Outline,
    outlineVariant = Color(0xFF1B2C42),
    error = Danger,
    onError = Color(0xFF2B0006),
)

private val Sans = FontFamily.SansSerif

private val CardboardTypography = Typography(
    headlineMedium = TextStyle(
        fontFamily = Sans, fontWeight = FontWeight.Bold, fontSize = 26.sp,
        lineHeight = 32.sp, letterSpacing = (-0.3).sp,
    ),
    titleLarge = TextStyle(
        fontFamily = Sans, fontWeight = FontWeight.Bold, fontSize = 20.sp, lineHeight = 26.sp,
    ),
    titleMedium = TextStyle(
        fontFamily = Sans, fontWeight = FontWeight.SemiBold, fontSize = 16.sp, lineHeight = 22.sp,
    ),
    bodyLarge = TextStyle(fontFamily = Sans, fontSize = 16.sp, lineHeight = 23.sp),
    bodyMedium = TextStyle(fontFamily = Sans, fontSize = 14.sp, lineHeight = 20.sp),
    bodySmall = TextStyle(fontFamily = Sans, fontSize = 12.sp, lineHeight = 17.sp),
    labelLarge = TextStyle(
        fontFamily = Sans, fontWeight = FontWeight.SemiBold, fontSize = 14.sp, lineHeight = 18.sp,
    ),
    labelMedium = TextStyle(
        fontFamily = Sans, fontWeight = FontWeight.SemiBold, fontSize = 12.sp,
        lineHeight = 16.sp, letterSpacing = 0.4.sp,
    ),
)

@Composable
fun CardboardTheme(content: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = CardboardColorScheme,
        typography = CardboardTypography,
        content = content,
    )
}
