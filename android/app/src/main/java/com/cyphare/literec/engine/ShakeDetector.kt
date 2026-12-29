package com.cyphare.literec.engine

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import kotlin.math.sqrt

class ShakeDetector(
    context: Context,
    private val onShakeDetected: () -> Unit
) : SensorEventListener {

    private val sensorManager = context.getSystemService(Context.SENSOR_SERVICE) as? SensorManager
    private val accelerometer = sensorManager?.getDefaultSensor(Sensor.TYPE_ACCELEROMETER)
    private var firstSpikeMs = 0L
    private var lastTriggerMs = 0L

    fun start() {
        val acc = accelerometer ?: return
        sensorManager?.registerListener(this, acc, SensorManager.SENSOR_DELAY_UI)
    }

    fun stop() {
        sensorManager?.unregisterListener(this)
    }

    override fun onSensorChanged(event: SensorEvent) {
        val x = event.values[0] / SensorManager.GRAVITY_EARTH
        val y = event.values[1] / SensorManager.GRAVITY_EARTH
        val z = event.values[2] / SensorManager.GRAVITY_EARTH
        val gForce = sqrt(x * x + y * y + z * z)
        if (gForce < 2.35f) return

        val now = System.currentTimeMillis()
        if (now - lastTriggerMs < 1500L) return

        if (firstSpikeMs == 0L || now - firstSpikeMs > 800L) {
            firstSpikeMs = now
        } else if (now - firstSpikeMs >= 140L) {
            firstSpikeMs = 0L
            lastTriggerMs = now
            onShakeDetected()
        }
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) {}
}
