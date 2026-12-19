package com.davidscardboard.app

import android.app.Application
import com.davidscardboard.app.net.CardboardRepository

class CardboardApp : Application() {
    val repository: CardboardRepository by lazy { CardboardRepository(this) }
}
