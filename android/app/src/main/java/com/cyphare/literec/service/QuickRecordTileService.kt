package com.cyphare.literec.service

import android.app.PendingIntent
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.os.Build
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import com.cyphare.literec.model.RecordingStateBus
import com.cyphare.literec.model.RecordingStatus
import com.cyphare.literec.ui.QuickStartActivity

class QuickRecordTileService : TileService() {

    override fun onStartListening() {
        super.onStartListening()
        syncTileState()
    }

    override fun onClick() {
        super.onClick()
        val snap = RecordingStateBus.snapshot()
        if (snap.status == RecordingStatus.RECORDING || snap.status == RecordingStatus.PAUSED) {
            val stopIntent = Intent(this, ScreenRecordService::class.java).setAction(ScreenRecordService.ACTION_STOP)
            startService(stopIntent)
            syncTileState()
            return
        }

        val launch = Intent(this, QuickStartActivity::class.java).apply {
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP)
        }
        if (Build.VERSION.SDK_INT >= 34) {
            val pi = PendingIntent.getActivity(
                this, 101, launch,
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
            )
            startActivityAndCollapse(pi)
        } else {
            @Suppress("DEPRECATION")
            startActivityAndCollapse(launch)
        }
    }

    private fun syncTileState() {
        val tile = qsTile ?: return
        val status = RecordingStateBus.snapshot().status
        val active = status == RecordingStatus.RECORDING || status == RecordingStatus.PAUSED
        tile.state = if (active) Tile.STATE_ACTIVE else Tile.STATE_INACTIVE
        tile.label = when (status) {
            RecordingStatus.RECORDING -> "Recording..."
            RecordingStatus.PAUSED -> "Paused"
            else -> "LiteRec"
        }
        tile.updateTile()
    }

    companion object {
        fun requestTileRefresh(context: Context) {
            try {
                requestListeningState(context, ComponentName(context, QuickRecordTileService::class.java))
            } catch (_: Throwable) {
            }
        }
    }
}
