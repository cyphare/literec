package com.cyphare.literec

import com.cyphare.literec.media.GifEncoder
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayOutputStream

class GifEncoderTest {

    @Test
    fun encodesValidLoopingGif89aWithExactLzwRoundTrip() {
        val w = 64
        val h = 48
        val baos = ByteArrayOutputStream()
        val encoder = GifEncoder(baos, w, h, fps = 12)

        val colors = intArrayOf(
            0xFFFF0000.toInt(),
            0xFF00FF00.toInt(),
            0xFF0000FF.toInt(),
            0xFFFFFF00.toInt(),
            0xFF00FFFF.toInt(),
            0xFFFF00FF.toInt()
        )
        val expectedFrames = ArrayList<ByteArray>()
        val pixels = IntArray(w * h)
        for (f in colors.indices) {
            val expectedIdx = ByteArray(w * h)
            for (y in 0 until h) {
                for (x in 0 until w) {
                    // Varied pattern to force LZW code-width expansion beyond 9 bits
                    val c = when {
                        (x + y + f * 3) % 7 == 0 -> 0xFF112233.toInt()
                        (x * 3 + y * 5 + f) % 11 == 0 -> 0xFFCC8844.toInt()
                        else -> colors[f]
                    }
                    pixels[y * w + x] = c
                    expectedIdx[y * w + x] = GifEncoder.mapArgbToPaletteIndex(c).toByte()
                }
            }
            expectedFrames.add(expectedIdx)
            encoder.writeFrameArgb(pixels)
        }
        encoder.finish()

        val bytes = baos.toByteArray()
        assertEquals("GIF89a", String(bytes, 0, 6, Charsets.US_ASCII))
        assertEquals(w, (bytes[6].toInt() and 0xFF) or ((bytes[7].toInt() and 0xFF) shl 8))
        assertEquals(h, (bytes[8].toInt() and 0xFF) or ((bytes[9].toInt() and 0xFF) shl 8))
        assertTrue("Expected NETSCAPE2.0 loop block", String(bytes, Charsets.ISO_8859_1).contains("NETSCAPE2.0"))
        assertEquals(0x3B.toByte(), bytes.last())
        assertEquals(6, encoder.frameCount)

        // Parse & LZW-decode every frame to verify 100% pixel-exact compliance
        val decodedFrames = decodeGifFrames(bytes)
        assertEquals(6, decodedFrames.size)
        for (f in expectedFrames.indices) {
            assertEquals("Frame $f pixel count mismatch", w * h, decodedFrames[f].size)
            for (p in 0 until w * h) {
                assertEquals("Frame $f pixel $p mismatch", expectedFrames[f][p], decodedFrames[f][p])
            }
        }
    }

    private fun decodeGifFrames(data: ByteArray): List<ByteArray> {
        val frames = ArrayList<ByteArray>()
        var pos = 13 + 768 // Header (6) + LSD (7) + 256-entry GCT (768)
        while (pos < data.size) {
            val tag = data[pos++].toInt() and 0xFF
            when (tag) {
                0x3B -> break
                0x21 -> {
                    pos++ // extension label
                    while (pos < data.size) {
                        val subLen = data[pos++].toInt() and 0xFF
                        if (subLen == 0) break
                        pos += subLen
                    }
                }
                0x2C -> {
                    // Image descriptor (9 remaining bytes: left, top, w, h, flags)
                    val imgW = (data[pos + 4].toInt() and 0xFF) or ((data[pos + 5].toInt() and 0xFF) shl 8)
                    val imgH = (data[pos + 6].toInt() and 0xFF) or ((data[pos + 7].toInt() and 0xFF) shl 8)
                    pos += 9
                    val minCodeSize = data[pos++].toInt() and 0xFF
                    val compressed = ByteArrayOutputStream()
                    while (pos < data.size) {
                        val subLen = data[pos++].toInt() and 0xFF
                        if (subLen == 0) break
                        compressed.write(data, pos, subLen)
                        pos += subLen
                    }
                    frames.add(decodeLzw(compressed.toByteArray(), minCodeSize, imgW * imgH))
                }
            }
        }
        return frames
    }

    private fun decodeLzw(stream: ByteArray, minCodeSize: Int, expectedPixels: Int): ByteArray {
        val clearCode = 1 shl minCodeSize
        val endCode = clearCode + 1
        var codeSize = minCodeSize + 1
        var nextCode = endCode + 1

        val prefix = IntArray(4096)
        val suffix = ByteArray(4096)
        val stack = ByteArray(4096)
        for (i in 0 until clearCode) suffix[i] = i.toByte()

        val out = ByteArrayOutputStream(expectedPixels)
        var bitBuf = 0
        var bitCount = 0
        var bytePos = 0

        fun readCode(): Int {
            while (bitCount < codeSize && bytePos < stream.size) {
                bitBuf = bitBuf or ((stream[bytePos++].toInt() and 0xFF) shl bitCount)
                bitCount += 8
            }
            if (bitCount < codeSize) return endCode
            val mask = (1 shl codeSize) - 1
            val code = bitBuf and mask
            bitBuf = bitBuf ushr codeSize
            bitCount -= codeSize
            return code
        }

        var oldCode = -1
        var firstChar = 0
        while (true) {
            val code = readCode()
            if (code == endCode) break
            if (code == clearCode) {
                codeSize = minCodeSize + 1
                nextCode = endCode + 1
                oldCode = -1
                continue
            }
            if (oldCode == -1) {
                out.write(suffix[code].toInt() and 0xFF)
                oldCode = code
                firstChar = code
                continue
            }
            var inCode = code
            var sp = 0
            if (code >= nextCode) {
                stack[sp++] = firstChar.toByte()
                inCode = oldCode
            }
            while (inCode >= clearCode) {
                stack[sp++] = suffix[inCode]
                inCode = prefix[inCode]
            }
            firstChar = suffix[inCode].toInt() and 0xFF
            stack[sp++] = firstChar.toByte()
            while (sp > 0) {
                out.write(stack[--sp].toInt() and 0xFF)
            }
            if (nextCode < 4096) {
                prefix[nextCode] = oldCode
                suffix[nextCode] = firstChar.toByte()
                nextCode++
                if (nextCode == (1 shl codeSize) && codeSize < 12) {
                    codeSize++
                }
            }
            oldCode = code
        }
        return out.toByteArray()
    }
}
