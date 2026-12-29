package com.cyphare.literec.media

import java.io.OutputStream
import kotlin.math.roundToInt

/**
 * Pure-Kotlin standards-compliant GIF89a + NETSCAPE2.0 looping animated GIF encoder.
 * Uses a fast O(1) 256-color palette (6x7x6 RGB cube + 4 extra grays) and exact variable-width LZW.
 */
class GifEncoder(
    private val out: OutputStream,
    private val width: Int,
    private val height: Int,
    fps: Int
) {
    private val delayCentiseconds: Int = (100.0 / fps.coerceIn(2, 30).toDouble()).roundToInt().coerceAtLeast(3)
    private val paletteRgb: ByteArray = buildPalette256()
    private val table = IntArray(4096 * 256) { -1 }
    private val usedSlots = IntArray(4096)
    private var usedCount = 0
    private var headerWritten = false
    private var finished = false
    var frameCount: Int = 0
        private set

    fun writeFrameArgb(argbPixels: IntArray) {
        if (finished) return
        require(argbPixels.size >= width * height) { "Pixel buffer smaller than width*height" }

        if (!headerWritten) {
            writeHeader()
            headerWritten = true
        }

        // Graphic Control Extension (8 bytes)
        out.write(0x21)
        out.write(0xF9)
        out.write(0x04)
        out.write(0x00) // no transparency, no disposal
        writeLe16(delayCentiseconds)
        out.write(0x00)
        out.write(0x00)

        // Image Descriptor (10 bytes)
        out.write(0x2C)
        writeLe16(0)
        writeLe16(0)
        writeLe16(width)
        writeLe16(height)
        out.write(0x00) // no local color table, non-interlaced

        val indexed = ByteArray(width * height)
        for (i in indexed.indices) {
            indexed[i] = mapArgbToPaletteIndex(argbPixels[i]).toByte()
        }

        writeLzwImageData(indexed)
        frameCount++
    }

    fun finish() {
        if (finished) return
        finished = true
        if (headerWritten) {
            out.write(0x3B) // GIF trailer
            out.flush()
        }
    }

    private fun writeHeader() {
        // Signature + Version: GIF89a
        out.write(byteArrayOf('G'.code.toByte(), 'I'.code.toByte(), 'F'.code.toByte(), '8'.code.toByte(), '9'.code.toByte(), 'a'.code.toByte()))
        // Logical Screen Descriptor
        writeLe16(width)
        writeLe16(height)
        out.write(0xF7) // Global Color Table flag (1), 8-bit color res (7), not sorted (0), 256 colors (7)
        out.write(0x00) // Background color index
        out.write(0x00) // Pixel aspect ratio
        // Global Color Table (768 bytes)
        out.write(paletteRgb)
        // NETSCAPE2.0 Infinite Loop Application Extension (19 bytes)
        out.write(
            byteArrayOf(
                0x21, 0xFF.toByte(), 0x0B,
                'N'.code.toByte(), 'E'.code.toByte(), 'T'.code.toByte(), 'S'.code.toByte(),
                'C'.code.toByte(), 'A'.code.toByte(), 'P'.code.toByte(), 'E'.code.toByte(),
                '2'.code.toByte(), '.'.code.toByte(), '0'.code.toByte(),
                0x03, 0x01, 0x00, 0x00, 0x00
            )
        )
    }

    private fun writeLzwImageData(indexed: ByteArray) {
        val minCodeSize = 8
        val clearCode = 1 shl minCodeSize // 256
        val endCode = clearCode + 1       // 257

        out.write(minCodeSize)
        val packer = LzwBitPacker(out)

        clearTable()
        var codeSize = minCodeSize + 1 // 9
        var nextCode = endCode + 1     // 258
        packer.writeCode(clearCode, codeSize)

        var prefix = indexed[0].toInt() and 0xFF
        for (i in 1 until indexed.size) {
            val k = indexed[i].toInt() and 0xFF
            val slot = (prefix shl 8) or k
            val existing = table[slot]
            if (existing >= 0) {
                prefix = existing
            } else {
                packer.writeCode(prefix, codeSize)
                if (nextCode < 4096) {
                    if (nextCode == (1 shl codeSize) && codeSize < 12) {
                        codeSize++
                    }
                    table[slot] = nextCode
                    usedSlots[usedCount++] = slot
                    nextCode++
                } else {
                    packer.writeCode(clearCode, codeSize)
                    clearTable()
                    codeSize = minCodeSize + 1
                    nextCode = endCode + 1
                }
                prefix = k
            }
        }

        packer.writeCode(prefix, codeSize)
        packer.writeCode(endCode, codeSize)
        packer.finish()
        out.write(0x00) // Block terminator
    }

    private fun clearTable() {
        for (i in 0 until usedCount) {
            table[usedSlots[i]] = -1
        }
        usedCount = 0
    }

    private fun writeLe16(value: Int) {
        out.write(value and 0xFF)
        out.write((value ushr 8) and 0xFF)
    }

    private class LzwBitPacker(private val out: OutputStream) {
        private val block = ByteArray(255)
        private var blockLen = 0
        private var bitBuf = 0
        private var bitCount = 0

        fun writeCode(code: Int, codeSize: Int) {
            bitBuf = bitBuf or (code shl bitCount)
            bitCount += codeSize
            while (bitCount >= 8) {
                block[blockLen++] = (bitBuf and 0xFF).toByte()
                bitBuf = bitBuf ushr 8
                bitCount -= 8
                if (blockLen == 255) flushBlock()
            }
        }

        fun finish() {
            if (bitCount > 0) {
                block[blockLen++] = (bitBuf and 0xFF).toByte()
                bitBuf = 0
                bitCount = 0
            }
            flushBlock()
        }

        private fun flushBlock() {
            if (blockLen > 0) {
                out.write(blockLen)
                out.write(block, 0, blockLen)
                blockLen = 0
            }
        }
    }

    companion object {
        fun buildPalette256(): ByteArray {
            val rgb = ByteArray(256 * 3)
            var idx = 0
            for (r in 0..5) {
                for (g in 0..6) {
                    for (b in 0..5) {
                        rgb[idx++] = ((r * 255) / 5).toByte()
                        rgb[idx++] = ((g * 255) / 6).toByte()
                        rgb[idx++] = ((b * 255) / 5).toByte()
                    }
                }
            }
            // 4 extra dark-studio neutrals (indices 252..255)
            val extras = intArrayOf(11, 15, 23, 19, 25, 38, 37, 48, 71, 148, 163, 184)
            for (v in extras) rgb[idx++] = v.toByte()
            return rgb
        }

        fun mapArgbToPaletteIndex(argb: Int): Int {
            val r = (argb ushr 16) and 0xFF
            val g = (argb ushr 8) and 0xFF
            val b = argb and 0xFF
            val ri = (r * 5 + 127) / 255
            val gi = (g * 6 + 127) / 255
            val bi = (b * 5 + 127) / 255
            return ri * 42 + gi * 6 + bi
        }
    }
}
