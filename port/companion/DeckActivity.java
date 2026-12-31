package org.jus.deck;

import android.Manifest;
import android.app.Activity;
import android.bluetooth.*;
import android.content.Context;
import android.content.pm.PackageManager;
import android.graphics.*;
import android.os.*;
import android.view.*;
import android.widget.*;
import java.io.*;
import java.util.UUID;
import java.util.concurrent.*;

/** Secure RFCOMM server for one selected, paired PC. No network or storage access. */
public final class DeckActivity extends Activity {
    private static final UUID SERVICE = UUID.fromString("c990b383-0922-4f10-9c63-9a95df18b13f");
    private BluetoothAdapter adapter;
    private volatile Session session;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        adapter = getSystemService(BluetoothManager.class).getAdapter();
        if (Build.VERSION.SDK_INT >= 31 && checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[]{Manifest.permission.BLUETOOTH_CONNECT}, 1);
        } else choose("Select your paired PC");
    }

    @Override public void onRequestPermissionsResult(int code, String[] permissions, int[] results) {
        super.onRequestPermissionsResult(code, permissions, results);
        if (results.length == 0 || results[0] != PackageManager.PERMISSION_GRANTED) { finish(); return; }
        choose("Select your paired PC");
    }

    private void choose(String message) {
        ScrollView scroll = new ScrollView(this);
        LinearLayout list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        list.setPadding(56, 72, 56, 56);
        scroll.addView(list);
        TextView title = new TextView(this);
        title.setTextSize(22);
        title.setText("JUS Deck    /    " + message);
        list.addView(title);
        TextView hint = new TextView(this);
        hint.setText("Pair in Bluetooth settings first. Launch JUS on the PC with --bluetooth-deck and your phone's paired name.");
        list.addView(hint);
        if (adapter != null && adapter.isEnabled()) {
            for (BluetoothDevice device : adapter.getBondedDevices()) {
                Button button = new Button(this);
                button.setText(device.getName() + "    " + device.getAddress());
                button.setOnClickListener(v -> {
                    DeckView view = new DeckView(this, device.getName());
                    setContentView(view);
                    session = new Session(device, view);
                    session.start();
                });
                list.addView(button);
            }
        }
        Button retry = new Button(this);
        retry.setText("Refresh paired devices");
        retry.setOnClickListener(v -> choose("Select your paired PC"));
        list.addView(retry);
        setContentView(scroll);
    }

    @Override protected void onStop() {
        Session old = session;
        session = null;
        if (old != null) { old.close(); choose("Disconnected"); }
        super.onStop();
    }

    private final class Session extends Thread {
        final BluetoothDevice pc;
        final DeckView view;
        final BlockingQueue<byte[]> reports = new ArrayBlockingQueue<>(64);
        volatile BluetoothServerSocket server;
        volatile BluetoothSocket socket;
        volatile boolean stopped;

        Session(BluetoothDevice pc, DeckView view) { this.pc = pc; this.view = view; }

        void close() {
            stopped = true;
            try { if (socket != null) socket.close(); } catch (IOException ignored) {}
            try { if (server != null) server.close(); } catch (IOException ignored) {}
            interrupt();
        }

        void send(int state, int x, int y) {
            if (!reports.offer(new byte[]{(byte)state, (byte)x, (byte)y})) close();
        }

        @Override public void run() {
            Thread writer = new Thread(() -> {
                try {
                    OutputStream out = socket.getOutputStream();
                    while (!stopped) { out.write(reports.take()); out.flush(); }
                } catch (IOException | InterruptedException e) { close(); }
            });
            try {
                server = adapter.listenUsingRfcommWithServiceRecord("JUS Deck", SERVICE);
                while (!stopped) {
                    socket = server.accept();
                    if (pc.equals(socket.getRemoteDevice())) break;
                    socket.close();
                }
                server.close();
                if (stopped) return;
                writer.start();
                DataInputStream in = new DataInputStream(new BufferedInputStream(socket.getInputStream()));
                DeckFrame decoder = new DeckFrame();
                while (!stopped) {
                    view.frame(decoder.read(in));
                    send(2, 0, 0);
                }
            } catch (IOException | SecurityException e) {
                runOnUiThread(() -> {
                    if (session == this) { session = null; choose("Connection ended. Tap PC to retry."); }
                });
            } finally { writer.interrupt(); close(); }
        }
    }

    private final class DeckView extends View {
        private final Bitmap bitmap = Bitmap.createBitmap(256, 192, Bitmap.Config.ARGB_8888);
        private final Rect target = new Rect();
        private final Paint paint = new Paint();
        private final String waiting;
        private boolean ready, pressed;
        private int lastX, lastY;
        DeckView(Context context, String pc) {
            super(context);
            waiting = "Waiting for " + pc;
            paint.setColor(0xFF8AD5FF);
            paint.setTextAlign(Paint.Align.CENTER);
            paint.setTextSize(android.util.TypedValue.applyDimension(android.util.TypedValue.COMPLEX_UNIT_SP,
                20, getResources().getDisplayMetrics()));
            setKeepScreenOn(true);
        }
        synchronized void frame(int[] pixels) {
            bitmap.setPixels(pixels, 0, 256, 0, 0, 256, 192);
            ready = true;
            postInvalidateOnAnimation();
        }
        @Override protected synchronized void onDraw(Canvas canvas) {
            canvas.drawColor(0xFF101824);
            int w = getWidth(), h = getHeight(), k = Math.min(w / 4, h / 3);
            int x = (w - 4*k) / 2, y = (h - 3*k) / 2;
            target.set(x, y, x + 4*k, y + 3*k);
            if (ready) canvas.drawBitmap(bitmap, null, target, paint);
            else canvas.drawText(waiting, w/2f, h/2f, paint);
        }
        @Override public boolean onTouchEvent(MotionEvent e) {
            Session link = session;
            if (link == null || !ready) return true;
            int action = e.getActionMasked();
            if (action != MotionEvent.ACTION_MOVE && action != MotionEvent.ACTION_DOWN &&
                action != MotionEvent.ACTION_UP && action != MotionEvent.ACTION_CANCEL) return true;
            int x = (int)e.getX(), y = (int)e.getY();
            boolean down = (action == MotionEvent.ACTION_DOWN || action == MotionEvent.ACTION_MOVE) && target.contains(x, y);
            if (down) {
                lastX = (x - target.left) * 256 / target.width();
                lastY = (y - target.top) * 192 / target.height();
            }
            if (down || pressed) link.send(down ? 1 : 0, lastX, lastY);
            pressed = down;
            return true;
        }
    }
}
