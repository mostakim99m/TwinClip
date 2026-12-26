package com.twinclip.app;

import java.nio.charset.StandardCharsets;
import java.util.UUID;

/** type: H hello, T text, A ack, P ping, O pong, G give me your clipboard, R reply to G. */
final class Msg {
    char type;
    String id, from, text;
    long ts;

    Msg(char type, String from, String text) {
        this.type = type;
        this.from = from;
        this.text = text;
        id = UUID.randomUUID().toString().replace("-", "");
        ts = System.currentTimeMillis();
    }

    byte[] bytes() {
        return (type + "\n" + id + "\n" + from + "\n" + ts + "\n" + text).getBytes(StandardCharsets.UTF_8);
    }

    static Msg parse(byte[] b) {
        try {
            String[] p = new String(b, StandardCharsets.UTF_8).split("\n", 5);
            if (p.length < 5 || p[0].length() != 1) return null;
            Msg m = new Msg(p[0].charAt(0), p[2], p[4]);
            m.id = p[1];
            m.ts = Long.parseLong(p[3]);
            return m;
        } catch (Exception e) {
            return null;
        }
    }
}
