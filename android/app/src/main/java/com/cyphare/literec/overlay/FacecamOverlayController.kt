package com.cyphare.literec.overlay

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Color
import android.graphics.Outline
import android.graphics.PixelFormat
import android.graphics.SurfaceTexture
import android.graphics.drawable.GradientDrawable
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.os.Handler
import android.os.HandlerThread
import android.provider.Settings
import android.view.Gravity
import android.view.MotionEvent
import android.view.Surface
import android.view.TextureView
import android.view.View
import android.view.ViewOutlineProvider
import android.view.WindowManager
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import kotlin.math.abs

class FacecamOverlayController(
    private val context: Context,
    private val onClosedByUser: () -> Unit
) {
    private val wm = context.getSystemService(Context.WINDOW_SERVICE) as WindowManager
    private val camManager = context.getSystemService(Context.CAMERA_SERVICE) as CameraManager

    private var rootFrame: FrameLayout? = null
    private var textureView: TextureView? = null
    private var controlsBar: LinearLayout? = null
    private var params: WindowManager.LayoutParams? = null

    private var camThread: HandlerThread? = null
    private var camHandler: Handler? = null
    private var cameraDevice: CameraDevice? = null
    private var captureSession: CameraCaptureSession? = null

    private var useFront = true
    private var isCircle = true
    private var sizeIndex = 1 // 0 = 96dp, 1 = 136dp, 2 = 176dp

    fun isShowing(): Boolean = rootFrame != null

    fun show() {
        if (rootFrame != null || !Settings.canDrawOverlays(context)) return
        val dp = context.resources.displayMetrics.density

        camThread = HandlerThread("LiteRec-Facecam").apply { start() }
        camHandler = Handler(camThread!!.looper)

        val container = FrameLayout(context).apply {
            background = GradientDrawable().apply {
                setColor(Color.parseColor("#131926"))
                setStroke((2.5f * dp).toInt(), Color.parseColor("#3B82F6"))
            }
            clipToOutline = true
        }

        val tv = TextureView(context).apply {
            layoutParams = FrameLayout.LayoutParams(
                FrameLayout.LayoutParams.MATCH_PARENT,
                FrameLayout.LayoutParams.MATCH_PARENT
            )
            surfaceTextureListener = object : TextureView.SurfaceTextureListener {
                override fun onSurfaceTextureAvailable(st: SurfaceTexture, width: Int, height: Int) {
                    openCamera(st)
                }
                override fun onSurfaceTextureSizeChanged(st: SurfaceTexture, width: Int, height: Int) {}
                override fun onSurfaceTextureDestroyed(st: SurfaceTexture): Boolean {
                    closeCameraOnly()
                    return true
                }
                override fun onSurfaceTextureUpdated(st: SurfaceTexture) {}
            }
        }
        textureView = tv
        container.addView(tv)

        val ctrlBar = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            visibility = View.GONE
            setPadding((4 * dp).toInt(), (4 * dp).toInt(), (4 * dp).toInt(), (4 * dp).toInt())
            background = GradientDrawable().apply {
                setColor(Color.parseColor("#CC0B0F17"))
            }
            layoutParams = FrameLayout.LayoutParams(
                FrameLayout.LayoutParams.MATCH_PARENT,
                FrameLayout.LayoutParams.WRAP_CONTENT,
                Gravity.BOTTOM
            )
        }
        ctrlBar.addView(makeMiniBtn("Flip", dp) {
            useFront = !useFront
            restartCamera()
        })
        ctrlBar.addView(makeMiniBtn("Shp", dp) {
            isCircle = !isCircle
            applySizeAndShape()
        })
        ctrlBar.addView(makeMiniBtn("Sz", dp) {
            sizeIndex = (sizeIndex + 1) % 3
            applySizeAndShape()
        })
        ctrlBar.addView(makeMiniBtn("X", dp) {
            hide()
            onClosedByUser()
        })
        controlsBar = ctrlBar
        container.addView(ctrlBar)

        val lp = WindowManager.LayoutParams(
            (136 * dp).toInt(),
            (136 * dp).toInt(),
            WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN,
            PixelFormat.TRANSLUCENT
        ).apply {
            gravity = Gravity.TOP or Gravity.START
            x = (24 * dp).toInt()
            y = (context.resources.displayMetrics.heightPixels - (260 * dp).toInt()).coerceAtLeast(100)
        }

        var sx = 0
        var sy = 0
        var rx = 0f
        var ry = 0f
        var moved = false

        container.setOnTouchListener { _, ev ->
            when (ev.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    sx = lp.x; sy = lp.y; rx = ev.rawX; ry = ev.rawY; moved = false; true
                }
                MotionEvent.ACTION_MOVE -> {
                    val dx = (ev.rawX - rx).toInt()
                    val dy = (ev.rawY - ry).toInt()
                    if (abs(dx) > 8 || abs(dy) > 8) moved = true
                    lp.x = sx + dx
                    lp.y = sy + dy
                    try { wm.updateViewLayout(container, lp) } catch (_: Throwable) {}
                    true
                }
                MotionEvent.ACTION_UP -> {
                    if (!moved) {
                        ctrlBar.visibility = if (ctrlBar.visibility == View.VISIBLE) View.GONE else View.VISIBLE
                    }
                    true
                }
                else -> false
            }
        }

        rootFrame = container
        params = lp
        applySizeAndShape()
        try {
            wm.addView(container, lp)
        } catch (_: Throwable) {
            hide()
        }
    }

    private fun makeMiniBtn(label: String, dp: Float, onClick: () -> Unit): TextView {
        return TextView(context).apply {
            text = label
            textSize = 9.5f
            setTextColor(Color.parseColor("#F8FAFC"))
            setPadding((5 * dp).toInt(), (3 * dp).toInt(), (5 * dp).toInt(), (3 * dp).toInt())
            setOnClickListener { onClick() }
        }
    }

    private fun applySizeAndShape() {
        val container = rootFrame ?: return
        val lp = params ?: return
        val dp = context.resources.displayMetrics.density
        val baseDp = when (sizeIndex) {
            0 -> 96
            2 -> 176
            else -> 136
        }
        val wPx = if (isCircle) (baseDp * dp).toInt() else ((baseDp * 1.25f) * dp).toInt()
        val hPx = (baseDp * dp).toInt()
        lp.width = wPx
        lp.height = hPx

        val radius = if (isCircle) hPx / 2f else 16f * dp
        (container.background as? GradientDrawable)?.cornerRadius = radius
        container.outlineProvider = object : ViewOutlineProvider() {
            override fun getOutline(view: View, outline: Outline) {
                if (isCircle) {
                    outline.setOval(0, 0, view.width, view.height)
                } else {
                    outline.setRoundRect(0, 0, view.width, view.height, 16f * dp)
                }
            }
        }
        try { wm.updateViewLayout(container, lp) } catch (_: Throwable) {}
    }

    private fun restartCamera() {
        closeCameraOnly()
        textureView?.surfaceTexture?.let { openCamera(it) }
    }

    @SuppressLint("MissingPermission")
    private fun openCamera(st: SurfaceTexture) {
        val targetFacing = if (useFront) CameraCharacteristics.LENS_FACING_FRONT else CameraCharacteristics.LENS_FACING_BACK
        val camId = try {
            camManager.cameraIdList.firstOrNull { id ->
                camManager.getCameraCharacteristics(id).get(CameraCharacteristics.LENS_FACING) == targetFacing
            } ?: camManager.cameraIdList.firstOrNull()
        } catch (_: Throwable) {
            null
        } ?: return

        try {
            camManager.openCamera(camId, object : CameraDevice.StateCallback() {
                override fun onOpened(camera: CameraDevice) {
                    cameraDevice = camera
                    startPreview(camera, st)
                }
                override fun onDisconnected(camera: CameraDevice) {
                    camera.close()
                    cameraDevice = null
                }
                override fun onError(camera: CameraDevice, error: Int) {
                    camera.close()
                    cameraDevice = null
                }
            }, camHandler)
        } catch (_: Throwable) {
        }
    }

    @Suppress("DEPRECATION")
    private fun startPreview(camera: CameraDevice, st: SurfaceTexture) {
        try {
            st.setDefaultBufferSize(480, 480)
            val surface = Surface(st)
            val reqBuilder = camera.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW).apply {
                addTarget(surface)
            }
            camera.createCaptureSession(listOf(surface), object : CameraCaptureSession.StateCallback() {
                override fun onConfigured(session: CameraCaptureSession) {
                    captureSession = session
                    try {
                        session.setRepeatingRequest(reqBuilder.build(), null, camHandler)
                    } catch (_: Throwable) {
                    }
                }
                override fun onConfigureFailed(session: CameraCaptureSession) {}
            }, camHandler)
        } catch (_: Throwable) {
        }
    }

    private fun closeCameraOnly() {
        try { captureSession?.close() } catch (_: Throwable) {}
        captureSession = null
        try { cameraDevice?.close() } catch (_: Throwable) {}
        cameraDevice = null
    }

    fun hide() {
        closeCameraOnly()
        camThread?.quitSafely()
        camThread = null
        camHandler = null
        rootFrame?.let {
            try { wm.removeView(it) } catch (_: Throwable) {}
        }
        rootFrame = null
        textureView = null
        controlsBar = null
        params = null
    }
}
