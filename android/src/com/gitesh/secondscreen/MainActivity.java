// =============================================================================
// RECONSTRUCTED SOURCE FILE
// =============================================================================
// Recovered by reverse engineering classes.dex inside SecondScreen_Android.apk
// (package com.gitesh.secondscreen, versionCode=2, versionName=2.0.0) using
// Android SDK dexdump.exe disassembly.
//
// Original Java source file (MainActivity.java) was not present on disk.
// Constants, packet framing, touch gesture thresholds, MediaCodec setup,
// threads, UI colors/layout, and control flow match the compiled DEX bytecode;
// original comments, formatting, and local variable names cannot be recovered.
// =============================================================================

package com.gitesh.secondscreen;

import android.app.Activity;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.media.MediaCodec;
import android.media.MediaFormat;
import android.os.Build;
import android.os.Bundle;
import android.util.Log;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.Surface;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.widget.FrameLayout;
import android.widget.TextView;
import java.io.BufferedInputStream;
import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.IOException;
import java.net.InetSocketAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.ByteBuffer;
import java.util.concurrent.LinkedBlockingQueue;

public class MainActivity extends Activity implements SurfaceHolder.Callback {
    public static final int LISTEN_PORT = 28400;
    private static final int PKT_CONFIG = 1;
    private static final int PKT_CSD = 2;
    private static final int PKT_KEYFRAME = 3;
    private static final int PKT_PFRAME = 4;
    private static final int PKT_PING = 5;
    private static final int PKT_TOUCH = 16;
    private static final int PKT_DISCONNECT = 17;
    private static final String TAG = "SecondScreen";
    private static final int TOUCH_DOWN = 0;
    private static final int TOUCH_MOVE = 1;
    private static final int TOUCH_UP = 2;
    private static final int TOUCH_RIGHT_CLICK = 3;
    private static final int TOUCH_SCROLL = 4;

    private volatile boolean destroyed = false;
    private volatile boolean surfaceReady = false;
    private volatile int videoWidth = 2400;
    private volatile int videoHeight = 1080;

    private final Object clientLock = new Object();
    private volatile Socket activeClient;
    private ServerSocket serverSocket;

    private final Object codecLock = new Object();
    private MediaCodec codec;

    private final LinkedBlockingQueue<byte[]> outboundQueue = new LinkedBlockingQueue<byte[]>(96);

    private SurfaceView surfaceView;
    private TextView statusPill;
    private TextView disconnectBtn;

    private int activePointerId = -1;
    private boolean multiTouchGesture = false;
    private float twoFingerStartY = 0f;
    private float twoFingerLastY = 0f;
    private boolean twoFingerMoved = false;
    private long twoFingerDownTime = 0L;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        setShowWhenLocked(true);
        setTurnScreenOn(true);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);

        WindowManager.LayoutParams lp = getWindow().getAttributes();
        lp.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
        getWindow().setAttributes(lp);

        FrameLayout root = new FrameLayout(this);
        root.setBackgroundColor(Color.parseColor("#090D16"));

        surfaceView = new SurfaceView(this);
        FrameLayout.LayoutParams svParams = new FrameLayout.LayoutParams(
            FrameLayout.LayoutParams.MATCH_PARENT,
            FrameLayout.LayoutParams.MATCH_PARENT,
            Gravity.CENTER);
        root.addView(surfaceView, svParams);
        surfaceView.getHolder().addCallback(this);
        surfaceView.setOnTouchListener((v, e) -> handleTouch(e));

        statusPill = makePill("#D9111827", "#E2E8F0", "Connecting...");
        FrameLayout.LayoutParams statusParams = new FrameLayout.LayoutParams(
            FrameLayout.LayoutParams.WRAP_CONTENT,
            FrameLayout.LayoutParams.WRAP_CONTENT,
            Gravity.CENTER);
        root.addView(statusPill, statusParams);

        disconnectBtn = makePill("#E6DC2626", "#FFFFFF", "Disconnect Second Screen");
        disconnectBtn.setVisibility(View.GONE);
        disconnectBtn.setOnClickListener(v -> {
            enqueueDisconnect();
            disconnectBtn.setVisibility(View.GONE);
            closeActiveClient();
        });
        FrameLayout.LayoutParams btnParams = new FrameLayout.LayoutParams(
            FrameLayout.LayoutParams.WRAP_CONTENT,
            FrameLayout.LayoutParams.WRAP_CONTENT,
            Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL);
        btnParams.bottomMargin = 48;
        root.addView(disconnectBtn, btnParams);

        setContentView(root);
        applyImmersive();

        Thread serverThread = new Thread(this::acceptLoop, "SecondScreenServer");
        serverThread.setDaemon(true);
        serverThread.start();
    }

    private TextView makePill(String bgHex, String fgHex, String text) {
        TextView tv = new TextView(this);
        tv.setText(text);
        tv.setTextColor(Color.parseColor(fgHex));
        tv.setTextSize(14f);
        tv.setTypeface(Typeface.DEFAULT_BOLD);
        tv.setPadding(42, 22, 42, 22);
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(Color.parseColor(bgHex));
        bg.setCornerRadius(999f);
        bg.setStroke(2, Color.parseColor("#33FFFFFF"));
        tv.setBackground(bg);
        return tv;
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) {
            applyImmersive();
        }
    }

    @SuppressWarnings("deprecation")
    private void applyImmersive() {
        if (Build.VERSION.SDK_INT >= 30) {
            WindowInsetsController controller = getWindow().getInsetsController();
            if (controller != null) {
                controller.hide(WindowInsets.Type.statusBars() | WindowInsets.Type.navigationBars());
                controller.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
            }
        } else {
            getWindow().getDecorView().setSystemUiVisibility(5894);
        }
    }

    private void updateSurfaceBounds(int width, int height) {
        videoWidth = width;
        videoHeight = height;
        runOnUiThread(() -> {
            View parent = (View) surfaceView.getParent();
            if (parent == null) {
                return;
            }
            int pw = parent.getWidth();
            int ph = parent.getHeight();
            if (pw <= 0 || ph <= 0) {
                return;
            }
            float videoAspect = (float) width / (float) height;
            float parentAspect = (float) pw / (float) ph;
            int tw = pw;
            int th = ph;
            if (Math.abs(parentAspect - videoAspect) > 0.01f) {
                if (parentAspect > videoAspect) {
                    tw = Math.round((float) ph * videoAspect);
                } else {
                    th = Math.round((float) pw / videoAspect);
                }
            }
            FrameLayout.LayoutParams params = (FrameLayout.LayoutParams) surfaceView.getLayoutParams();
            if (params.width != tw || params.height != th) {
                params.width = tw;
                params.height = th;
                params.gravity = Gravity.CENTER;
                surfaceView.setLayoutParams(params);
            }
        });
    }

    private boolean handleTouch(MotionEvent e) {
        int action = e.getActionMasked();
        int count = e.getPointerCount();
        int vw = Math.max(1, surfaceView.getWidth());
        int vh = Math.max(1, surfaceView.getHeight());

        if (action == MotionEvent.ACTION_POINTER_DOWN && count >= 3) {
            multiTouchGesture = true;
            disconnectBtn.setVisibility(disconnectBtn.getVisibility() == View.VISIBLE ? View.GONE : View.VISIBLE);
            return true;
        }

        if (action == MotionEvent.ACTION_POINTER_DOWN && count == 2) {
            multiTouchGesture = true;
            twoFingerDownTime = System.currentTimeMillis();
            twoFingerMoved = false;
            twoFingerStartY = (e.getY(0) + e.getY(1)) * 0.5f;
            twoFingerLastY = twoFingerStartY;
            return true;
        }

        if (count == 2 && action == MotionEvent.ACTION_MOVE && multiTouchGesture) {
            float avgY = (e.getY(0) + e.getY(1)) * 0.5f;
            if (Math.abs(avgY - twoFingerStartY) > 18f) {
                twoFingerMoved = true;
            }
            float dy = avgY - twoFingerLastY;
            if (Math.abs(dy) >= 24f) {
                int wheelDelta = Math.round(dy / 24f) * 120;
                float avgX = (e.getX(0) + e.getX(1)) * 0.5f;
                enqueueTouch(TOUCH_SCROLL, avgX / (float) vw, avgY / (float) vh, wheelDelta);
                twoFingerLastY = avgY;
            }
            return true;
        }

        if (action == MotionEvent.ACTION_POINTER_UP && multiTouchGesture && count == 2) {
            if (!twoFingerMoved && (System.currentTimeMillis() - twoFingerDownTime) < 400L) {
                float avgX = (e.getX(0) + e.getX(1)) * 0.5f;
                float avgY = (e.getY(0) + e.getY(1)) * 0.5f;
                enqueueTouch(TOUCH_RIGHT_CLICK, avgX / (float) vw, avgY / (float) vh, 0);
            }
            return true;
        }

        if (action == MotionEvent.ACTION_UP || action == MotionEvent.ACTION_CANCEL) {
            if (multiTouchGesture) {
                multiTouchGesture = false;
                activePointerId = -1;
                return true;
            }
            if (activePointerId != -1) {
                int idx = e.findPointerIndex(activePointerId);
                if (idx >= 0) {
                    enqueueTouch(TOUCH_UP, e.getX(idx) / (float) vw, e.getY(idx) / (float) vh, 0);
                }
                activePointerId = -1;
            }
            return true;
        }

        if (multiTouchGesture) {
            return true;
        }

        if (action == MotionEvent.ACTION_DOWN) {
            if (disconnectBtn.getVisibility() == View.VISIBLE) {
                disconnectBtn.setVisibility(View.GONE);
            }
            activePointerId = e.getPointerId(0);
            enqueueTouch(TOUCH_DOWN, e.getX(0) / (float) vw, e.getY(0) / (float) vh, 0);
            return true;
        }

        if (action == MotionEvent.ACTION_MOVE && activePointerId != -1) {
            int idx = e.findPointerIndex(activePointerId);
            if (idx >= 0) {
                enqueueTouch(TOUCH_MOVE, e.getX(idx) / (float) vw, e.getY(idx) / (float) vh, 0);
            }
            return true;
        }

        return true;
    }

    private void enqueueTouch(int kind, float nx, float ny, int scrollDelta) {
        int ix = Math.max(0, Math.min(65535, Math.round(nx * 65535f)));
        int iy = Math.max(0, Math.min(65535, Math.round(ny * 65535f)));

        byte[] pkt = new byte[] {
            (byte) PKT_TOUCH,
            0, 0, 0, 7,
            (byte) kind,
            (byte) ((ix >> 8) & 0xFF),
            (byte) (ix & 0xFF),
            (byte) ((iy >> 8) & 0xFF),
            (byte) (iy & 0xFF),
            (byte) ((scrollDelta >> 8) & 0xFF),
            (byte) (scrollDelta & 0xFF)
        };

        if (!outboundQueue.offer(pkt) && kind == TOUCH_MOVE) {
            outboundQueue.poll();
            outboundQueue.offer(pkt);
        }
    }

    private void enqueueDisconnect() {
        byte[] pkt = new byte[] { PKT_DISCONNECT, 0, 0, 0, 0 };
        outboundQueue.clear();
        outboundQueue.offer(pkt);
    }

    private void acceptLoop() {
        try {
            serverSocket = new ServerSocket();
            serverSocket.setReuseAddress(true);
            serverSocket.bind(new InetSocketAddress(LISTEN_PORT));
            while (!destroyed) {
                final Socket client = serverSocket.accept();
                Thread clientThread = new Thread(() -> handleClient(client), "SecondScreenClient");
                clientThread.setDaemon(true);
                clientThread.start();
            }
        } catch (IOException ignored) {
        }
    }

    private void closeActiveClient() {
        Socket old;
        synchronized (clientLock) {
            old = activeClient;
            activeClient = null;
        }
        if (old != null) {
            try {
                old.close();
            } catch (IOException ignored) {
            }
        }
    }

    private void closeClientIfActive(Socket client) {
        boolean shouldClose;
        synchronized (clientLock) {
            shouldClose = (activeClient == client);
            if (shouldClose) {
                activeClient = null;
            }
        }
        if (client != null) {
            try {
                client.close();
            } catch (IOException ignored) {
            }
        }
    }

    private void handleClient(Socket socket) {
        Socket prev;
        synchronized (clientLock) {
            prev = activeClient;
            activeClient = socket;
            if (prev != null) {
                try {
                    prev.close();
                } catch (IOException ignored) {
                }
            }
        }

        outboundQueue.clear();
        try {
            socket.setTcpNoDelay(true);
            socket.setReceiveBufferSize(524288);
        } catch (IOException ignored) {
        }

        Thread writer = new Thread(() -> {
            try {
                DataOutputStream out = new DataOutputStream(socket.getOutputStream());
                while (!destroyed && activeClient == socket && !socket.isClosed()) {
                    byte[] pkt = outboundQueue.take();
                    out.write(pkt);
                    out.flush();
                }
            } catch (InterruptedException | IOException ignored) {
            }
        }, "SecondScreenWriter");
        writer.setDaemon(true);
        writer.start();

        try {
            DataInputStream in = new DataInputStream(new BufferedInputStream(socket.getInputStream(), 65536));
            boolean firstFrameShown = false;
            long frameIdx = 0L;

            while (!destroyed && activeClient == socket) {
                int pktType = in.readUnsignedByte();
                int len = in.readInt();
                if (len < 0 || len > 16777216) {
                    break;
                }
                byte[] payload = new byte[len];
                if (len > 0) {
                    in.readFully(payload);
                }

                if (pktType == PKT_PING) {
                    continue;
                }

                if (pktType == PKT_CONFIG && len >= 4) {
                    int w = ((payload[0] & 0xFF) << 8) | (payload[1] & 0xFF);
                    int h = ((payload[2] & 0xFF) << 8) | (payload[3] & 0xFF);
                    if (w > 0 && h > 0) {
                        updateSurfaceBounds(w, h);
                        initCodec(w, h, null);
                    }
                } else if (pktType == PKT_CSD && len > 0) {
                    initCodec(videoWidth, videoHeight, payload);
                } else if ((pktType == PKT_KEYFRAME || pktType == PKT_PFRAME) && len > 0) {
                    synchronized (codecLock) {
                        if (codec == null) {
                            initCodecLocked(videoWidth, videoHeight, null);
                        }
                        if (codec != null) {
                            int inIdx = codec.dequeueInputBuffer(50000L);
                            if (inIdx >= 0) {
                                ByteBuffer buf = codec.getInputBuffer(inIdx);
                                if (buf != null && buf.capacity() >= len) {
                                    buf.clear();
                                    buf.put(payload);
                                    int flags = (pktType == PKT_KEYFRAME) ? MediaCodec.BUFFER_FLAG_KEY_FRAME : 0;
                                    codec.queueInputBuffer(inIdx, 0, len, frameIdx * 16666L, flags);
                                    frameIdx++;
                                } else {
                                    codec.queueInputBuffer(inIdx, 0, 0, 0L, 0);
                                }
                            }
                            if (drainCodecOutputLocked() && !firstFrameShown) {
                                runOnUiThread(() -> statusPill.setVisibility(View.GONE));
                                firstFrameShown = true;
                            }
                        }
                    }
                }
            }
        } catch (Exception ex) {
            Log.e(TAG, "client stream error", ex);
        } finally {
            closeClientIfActive(socket);
            writer.interrupt();
            if (!destroyed && activeClient == null) {
                releaseCodec();
                runOnUiThread(() -> {
                    statusPill.setText("Connecting...");
                    statusPill.setVisibility(View.VISIBLE);
                    disconnectBtn.setVisibility(View.GONE);
                });
            }
        }
    }

    private void initCodec(int width, int height, byte[] csd) {
        synchronized (codecLock) {
            initCodecLocked(width, height, csd);
        }
    }

    private void initCodecLocked(int width, int height, byte[] csd) {
        long deadline = System.currentTimeMillis() + 3000L;
        while (!surfaceReady && !destroyed && System.currentTimeMillis() < deadline) {
            try {
                Thread.sleep(20L);
            } catch (InterruptedException ignored) {
            }
        }

        Surface surface = surfaceView.getHolder().getSurface();
        if (surface == null || !surface.isValid()) {
            return;
        }

        releaseCodecLocked();
        try {
            MediaCodec decoder = MediaCodec.createDecoderByType("video/avc");
            MediaFormat format = MediaFormat.createVideoFormat("video/avc", width, height);
            if (Build.VERSION.SDK_INT >= 30) {
                format.setInteger("low-latency", 1);
            }
            if (csd != null && csd.length > 0) {
                format.setByteBuffer("csd-0", ByteBuffer.wrap(csd));
            }
            decoder.configure(format, surface, null, 0);
            decoder.start();
            codec = decoder;
        } catch (Exception ex) {
            Log.e(TAG, "initCodecLocked failed", ex);
            releaseCodecLocked();
        }
    }

    private boolean drainCodecOutputLocked() {
        if (codec == null) {
            return false;
        }
        boolean rendered = false;
        MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
        long timeoutUs = 4000L;
        while (true) {
            int outIdx = codec.dequeueOutputBuffer(info, timeoutUs);
            if (outIdx >= 0) {
                codec.releaseOutputBuffer(outIdx, true);
                rendered = true;
                timeoutUs = 0L;
            } else if (outIdx == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                timeoutUs = 0L;
            } else {
                return rendered;
            }
        }
    }

    private void releaseCodec() {
        synchronized (codecLock) {
            releaseCodecLocked();
        }
    }

    private void releaseCodecLocked() {
        if (codec != null) {
            try {
                codec.stop();
            } catch (Exception ignored) {
            }
            try {
                codec.release();
            } catch (Exception ignored) {
            }
            codec = null;
        }
    }

    @Override
    public void surfaceCreated(SurfaceHolder holder) {
        surfaceReady = true;
    }

    @Override
    public void surfaceChanged(SurfaceHolder holder, int format, int width, int height) {
        surfaceReady = true;
    }

    @Override
    public void surfaceDestroyed(SurfaceHolder holder) {
        surfaceReady = false;
        releaseCodec();
    }

    @Override
    protected void onDestroy() {
        destroyed = true;
        closeActiveClient();
        if (serverSocket != null) {
            try {
                serverSocket.close();
            } catch (IOException ignored) {
            }
        }
        releaseCodec();
        super.onDestroy();
    }
}
