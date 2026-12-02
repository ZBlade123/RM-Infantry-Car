package com.rm.drive;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.view.MotionEvent;
import android.view.View;

/** Spring-centred, single-owner stick. Lifting the active finger cannot hand off to another finger. */
final class Stick extends View {
    interface Change { void move(float right, float up); }
    private final Paint pen = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final int accent;
    private final Change change;
    private int pointer = -1;
    private float x, y;
    Stick(Context c, int accent, String label, Change change) {
        super(c); this.accent = accent; this.change = change;
        setContentDescription(label);
    }
    private float radius() { return Math.max(1, Math.min(getWidth(), getHeight()) * .44f); }
    void reset() { pointer = -1; x = y = 0; change.move(0, 0); invalidate(); }
    @Override protected void onDraw(Canvas canvas) {
        float r = radius();
        canvas.save(); canvas.translate(getWidth() / 2f, getHeight() / 2f);
        pen.setStyle(Paint.Style.FILL); pen.setColor(0xff142a36); canvas.drawCircle(0, 0, r, pen);
        pen.setStyle(Paint.Style.STROKE); pen.setStrokeWidth(2 * getResources().getDisplayMetrics().density);
        pen.setColor(0xff365160); canvas.drawCircle(0, 0, r, pen); canvas.drawCircle(0, 0, .62f*r, pen);
        pen.setStrokeWidth(1); canvas.drawLine(-r, 0, r, 0, pen); canvas.drawLine(0, -r, 0, r, pen);
        pen.setStyle(Paint.Style.FILL); pen.setColor(accent);
        canvas.drawCircle(x*r*.76f, -y*r*.76f, r*.22f, pen);
        pen.setColor(Color.rgb(24, 43, 52)); canvas.drawCircle(x*r*.76f, -y*r*.76f, r*.055f, pen);
        canvas.restore();
    }
    @Override public boolean onTouchEvent(MotionEvent e) {
        if (!isEnabled()) return false;
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
                pointer = e.getPointerId(0); break;
            case MotionEvent.ACTION_MOVE: break;
            case MotionEvent.ACTION_POINTER_UP:
                if (e.getPointerId(e.getActionIndex()) == pointer) reset();
                return true;
            case MotionEvent.ACTION_CANCEL:
            case MotionEvent.ACTION_UP: reset(); return true;
            default: return true;
        }
        if (pointer == -1) return true;
        int i = e.findPointerIndex(pointer);
        if (i < 0) return true;
        float r = radius()*.76f;
        x = (e.getX(i)-getWidth()/2f)/r; y = (getHeight()/2f-e.getY(i))/r;
        float length = (float)Math.hypot(x, y);
        if (length < .12f) x = y = 0;
        else if (length > 1) { x /= length; y /= length; }
        change.move(x, y); invalidate(); return true;
    }
}
