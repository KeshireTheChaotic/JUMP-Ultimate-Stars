package org.jus.deck;

import java.io.*;
import java.util.zip.InflaterInputStream;

/** One decoder per connection, matching DeckEncoder in Jus.Host. */
final class DeckFrame {
    private final byte[] delta = new byte[256 * 192 * 2];
    private final int[] rgb = new int[256 * 192], pixels = new int[256 * 192];

    int[] read(DataInputStream in) throws IOException {
        int length = in.readInt();
        if (length <= 0 || length > delta.length + 1024) throw new IOException("Frame size");
        byte[] compressed = new byte[length];
        in.readFully(compressed);
        try (DataInputStream z = new DataInputStream(new InflaterInputStream(new ByteArrayInputStream(compressed)))) {
            z.readFully(delta);
            if (z.read() != -1) throw new IOException("Extra pixel data");
        }
        for (int i = 0; i < pixels.length; i++) {
            int c = rgb[i] ^= ((delta[i*2] & 255) << 8) | (delta[i*2+1] & 255);
            int red = (c >> 11) * 255 / 31, green = (c >> 5 & 63) * 255 / 63, blue = (c & 31) * 255 / 31;
            pixels[i] = 0xFF000000 | (red << 16) | (green << 8) | blue;
        }
        return pixels;
    }
}
