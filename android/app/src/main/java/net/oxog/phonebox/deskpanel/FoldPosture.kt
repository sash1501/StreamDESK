package net.oxog.phonebox.deskpanel

import android.app.Activity
import android.content.pm.PackageManager
import android.os.Build
import android.util.Log
import androidx.core.util.Consumer
import androidx.window.java.layout.WindowInfoTrackerCallbackAdapter
import androidx.window.layout.FoldingFeature
import androidx.window.layout.WindowInfoTracker
import androidx.window.layout.WindowLayoutInfo
import androidx.window.layout.WindowMetricsCalculator
import org.json.JSONObject
import java.util.concurrent.Executor

/**
 * StreamDESK: watches the hinge of a foldable (Galaxy Z Fold and others) through Jetpack WindowManager and reports
 * the posture to the panel.
 *
 * Postures (the JSON the panel receives through window.onFoldPosture and Android.foldPosture):
 *  - "tabletop": half open, the fold runs across the window (the "L" on the desk: one half stands, one lies flat)
 *  - "book":     half open, the fold runs top to bottom (held like a book)
 *  - "flat":     fully open
 *  - "cover":    a foldable shown on its narrow outer screen (closed, or stood up as a tent)
 *  - "none":     no fold in this window (a phone that does not fold)
 *
 * top / bottom are the fold's edges as fractions of the window height (0..1), so the panel can split its own
 * CSS pixels without knowing the screen density. For "book" left / right are given as fractions of the width.
 *
 * Every call is guarded: a phone without WindowManager extensions simply never reports a fold.
 */
class FoldPosture(
    private val activity: Activity,
    private val onChange: (posture: String, json: String) -> Unit,
) {
    @Volatile var json: String = NONE_JSON
        private set
    @Volatile var posture: String = "none"
        private set

    private var adapter: WindowInfoTrackerCallbackAdapter? = null
    private val executor = Executor { r -> activity.runOnUiThread(r) }
    private var last: WindowLayoutInfo? = null
    private val listener = Consumer<WindowLayoutInfo> { info -> last = info; read(info) }

    /** A foldable has a hinge sensor; its outer screen is phone-sized (under 600 dp across), the inner one is not. */
    private val foldable: Boolean by lazy {
        try {
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.R &&
                activity.packageManager.hasSystemFeature(PackageManager.FEATURE_SENSOR_HINGE_ANGLE)
        } catch (_: Throwable) { false }
    }
    private fun onCover() = foldable && activity.resources.configuration.smallestScreenWidthDp in 1 until 600

    /** Re-reads after a configuration change: moving between the inner and the outer screen changes the size first. */
    fun refresh() { read(last) }

    fun start() {
        if (adapter != null) return
        try {
            val a = WindowInfoTrackerCallbackAdapter(WindowInfoTracker.getOrCreate(activity))
            a.addWindowLayoutInfoListener(activity, executor, listener)
            adapter = a
        } catch (t: Throwable) {
            Log.w(TAG, "no window layout info on this phone", t)
        }
    }

    fun stop() {
        try { adapter?.removeWindowLayoutInfoListener(listener) } catch (_: Throwable) {}
        adapter = null
    }

    private fun read(info: WindowLayoutInfo?) {
        val fold = info?.displayFeatures.orEmpty().filterIsInstance<FoldingFeature>().firstOrNull()
        // the fold's bounds are in window coordinates: measure them against the window itself
        val win = try { WindowMetricsCalculator.getOrCreate().computeCurrentWindowMetrics(activity).bounds } catch (_: Throwable) { null }
        val w = (win?.width() ?: activity.window?.decorView?.width ?: 0).coerceAtLeast(1)
        val h = (win?.height() ?: activity.window?.decorView?.height ?: 0).coerceAtLeast(1)
        val o = JSONObject()
        val p = when {
            fold == null && onCover() -> "cover"
            fold == null -> "none"
            fold.state == FoldingFeature.State.HALF_OPENED && fold.orientation == FoldingFeature.Orientation.HORIZONTAL -> "tabletop"
            fold.state == FoldingFeature.State.HALF_OPENED -> "book"
            else -> "flat"
        }
        o.put("posture", p)
        if (fold != null) {
            val b = fold.bounds
            o.put("top", (b.top.toDouble() / h).coerceIn(0.0, 1.0))
            o.put("bottom", (b.bottom.toDouble() / h).coerceIn(0.0, 1.0))
            o.put("left", (b.left.toDouble() / w).coerceIn(0.0, 1.0))
            o.put("right", (b.right.toDouble() / w).coerceIn(0.0, 1.0))
            o.put("separating", fold.isSeparating)
        }
        val next = o.toString()
        if (next == json) return
        json = next
        posture = p
        onChange(p, next)
    }

    companion object {
        private const val TAG = "FoldPosture"
        const val NONE_JSON = "{\"posture\":\"none\"}"
    }
}
