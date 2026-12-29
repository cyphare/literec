package com.cyphare.literec

import android.content.pm.ServiceInfo
import com.cyphare.literec.model.FgsTypeHelper
import com.cyphare.literec.model.PtsClock
import com.cyphare.literec.model.VideoSizing
import org.junit.Assert.assertEquals
import org.junit.Test

class RecordingConfigTest {

    @Test
    fun alignsOddPortraitAndLandscapeDimensions() {
        val (pw, ph) = VideoSizing.computeAlignedSize(1081, 2401, "720p")
        assertEquals(0, pw % 2)
        assertEquals(0, ph % 2)
        assertEquals(720, pw)

        val (lw, lh) = VideoSizing.computeAlignedSize(2400, 1080, "1080p")
        assertEquals(2400, lw)
        assertEquals(1080, lh)
    }

    @Test
    fun computesAndroid14DynamicForegroundServiceTypesSafely() {
        // Video only without audio/camera grants -> ONLY MEDIA_PROJECTION
        val videoOnly = FgsTypeHelper.computeServiceTypes(
            sdkInt = 34,
            wantsAudio = true,
            hasRecordAudioPerm = false,
            wantsCamera = true,
            hasCameraPerm = false
        )
        assertEquals(ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION, videoOnly)

        // All granted -> MEDIA_PROJECTION | MICROPHONE | CAMERA
        val full = FgsTypeHelper.computeServiceTypes(
            sdkInt = 34,
            wantsAudio = true,
            hasRecordAudioPerm = true,
            wantsCamera = true,
            hasCameraPerm = true
        )
        assertEquals(
            ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION or
                ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE or
                ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA,
            full
        )
    }

    @Test
    fun ptsClockRemovesPausedIntervalCleanly() {
        var nowUs = 1_000_000L
        val clock = PtsClock { nowUs }
        clock.start()

        nowUs += 1_000_000L // 1.0s recorded
        assertEquals(1_000_000L, clock.activeElapsedUs())

        clock.pause()
        nowUs += 2_500_000L // 2.5s paused
        assertEquals(1_000_000L, clock.activeElapsedUs())

        clock.resume()
        nowUs += 500_000L // +0.5s recorded => total 1.5s active
        assertEquals(1_500_000L, clock.activeElapsedUs())
        assertEquals(1_500_000L, clock.adjustCodecPtsUs(rawPtsUs = 5_000_000L, firstRawPtsUs = 1_000_000L))
    }
}
