package com.cyphare.literec

import com.cyphare.literec.engine.AudioMixerEngine
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class AudioMixerTest {

    @Test
    fun mixesInternalAndMicWithGainAndSoftClamping() {
        val internal = shortArrayOf(10000, -10000, 25000, -25000)
        val mic = shortArrayOf(5000, -5000, 20000, -20000)
        val out = ShortArray(4)

        AudioMixerEngine.mixStereoPcm16(
            internalBuf = internal,
            internalRead = 4,
            internalGain = 1.0f,
            micBuf = mic,
            micRead = 4,
            micGain = 1.0f,
            outBuf = out,
            stereoFrames = 2
        )

        assertEquals(15000.toShort(), out[0])
        assertEquals((-15000).toShort(), out[1])
        assertEquals(Short.MAX_VALUE, out[2])
        assertEquals(Short.MIN_VALUE, out[3])
    }

    @Test
    fun handlesSilenceUnderflowAndMonoToStereo() {
        val mono = shortArrayOf(1234, -4321)
        val stereo = ShortArray(4)
        AudioMixerEngine.monoToStereo(mono, 2, stereo)
        assertEquals(1234.toShort(), stereo[0])
        assertEquals(1234.toShort(), stereo[1])
        assertEquals((-4321).toShort(), stereo[2])
        assertEquals((-4321).toShort(), stereo[3])

        val out = ShortArray(4)
        AudioMixerEngine.mixStereoPcm16(
            internalBuf = ShortArray(4),
            internalRead = 0, // loopback silent
            internalGain = 1.0f,
            micBuf = stereo,
            micRead = 4,
            micGain = 0.5f,
            outBuf = out,
            stereoFrames = 2
        )
        assertEquals(617.toShort(), out[0])
        assertEquals((-2160).toShort(), out[2])

        val peak = AudioMixerEngine.computeNormalizedPeak(shortArrayOf(0, -16384, 8000), 3)
        assertTrue(peak in 0.49f..0.51f)
    }
}
