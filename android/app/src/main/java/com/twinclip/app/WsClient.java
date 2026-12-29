package com.twinclip.app;

import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.DataInputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.Base64;
import javax.net.ssl.SSLParameters;
import javax.net.ssl.SSLSocket;
import javax.net.ssl.SSLSocketFactory;

/** Small WebSocket client, so the app needs no networking library. */
final class WsClient {
    private static final int MAX = 1 << 20;
    private final Socket sock;
    private final DataInputStream in;
    private final OutputStream out;
    private final SecureRandom rnd = new SecureRandom();

    WsClient(String base, String path) throws Exception {
        URI u = URI.create(base);
        boolean tls = !"http".equalsIgnoreCase(u.getScheme()) && !"ws".equalsIgnoreCase(u.getScheme());
        int port = u.getPort() > 0 ? u.getPort() : (tls ? 443 : 80);
        Socket s = new Socket();
        try {
            s.connect(new InetSocketAddress(u.getHost(), port), 10000);
            s.setSoTimeout(15000);
            if (tls) {
                SSLSocket t = (SSLSocket) ((SSLSocketFactory) SSLSocketFactory.getDefault())
                        .createSocket(s, u.getHost(), port, true);
                SSLParameters p = t.getSSLParameters();
                p.setEndpointIdentificationAlgorithm("HTTPS");
                t.setSSLParameters(p);
                t.startHandshake();
                s = t;
            }
            s.setTcpNoDelay(true);
            in = new DataInputStream(new BufferedInputStream(s.getInputStream()));
            out = s.getOutputStream();
            byte[] k = new byte[16];
            rnd.nextBytes(k);
            String key = Base64.getEncoder().encodeToString(k);
            String host = u.getHost() + (u.getPort() > 0 ? ":" + u.getPort() : "");
            out.write(("GET " + path + " HTTP/1.1\r\nHost: " + host + "\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                    + "Sec-WebSocket-Key: " + key + "\r\nSec-WebSocket-Version: 13\r\n\r\n").getBytes(StandardCharsets.US_ASCII));
            out.flush();
            String head = readHead();
            String want = Base64.getEncoder().encodeToString(MessageDigest.getInstance("SHA-1")
                    .digest((key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").getBytes(StandardCharsets.US_ASCII)));
            if (!head.startsWith("HTTP/1.1 101") || !head.contains(want)) throw new IOException("relay refused");
        } catch (Exception e) {
            try { s.close(); } catch (IOException ignored) { }
            throw e;
        }
        sock = s;
    }

    private String readHead() throws IOException {
        StringBuilder b = new StringBuilder();
        while (b.length() < 16384) {
            b.append((char) in.readUnsignedByte());
            if (b.length() > 3 && b.substring(b.length() - 4).equals("\r\n\r\n")) return b.toString();
        }
        throw new IOException("bad reply");
    }

    void timeout(int ms) throws IOException { sock.setSoTimeout(ms); }

    synchronized void send(int op, byte[] d) throws IOException {
        ByteArrayOutputStream f = new ByteArrayOutputStream(d.length + 14);
        f.write(0x80 | op);
        if (d.length < 126) f.write(0x80 | d.length);
        else if (d.length < 65536) { f.write(0x80 | 126); f.write(d.length >> 8); f.write(d.length); }
        else {
            f.write(0x80 | 127);
            for (int i = 7; i >= 0; i--) f.write((int) (((long) d.length) >> (8 * i)));
        }
        byte[] m = new byte[4];
        rnd.nextBytes(m);
        f.write(m, 0, 4);
        for (int i = 0; i < d.length; i++) f.write(d[i] ^ m[i & 3]);
        out.write(f.toByteArray());
        out.flush();
    }

    /** Next binary message. Text messages (the relay's "pong") come back as an empty array. */
    byte[] read() throws IOException {
        ByteArrayOutputStream msg = new ByteArrayOutputStream();
        int kind = 0;
        while (true) {
            int a = in.readUnsignedByte(), b = in.readUnsignedByte();
            int op = a & 15;
            long n = b & 127;
            if (n == 126) n = in.readUnsignedShort();
            else if (n == 127) n = in.readLong();
            if (n < 0 || n > MAX || msg.size() + n > MAX) throw new IOException("too big");
            byte[] d = new byte[(int) n];
            in.readFully(d);
            if (op == 8) throw new IOException("closed");
            if (op == 9) { send(10, d); continue; }
            if (op == 10) continue;
            if (op != 0) kind = op;
            msg.write(d, 0, d.length);
            if ((a & 0x80) != 0) return kind == 2 ? msg.toByteArray() : new byte[0];
        }
    }

    /** Closing a TLS socket talks to the network, which Android forbids on the main thread (it crashed the app
     *  when the screen opened while the PC was offline), so from there it is closed on a short-lived thread. */
    void close() {
        Runnable c = () -> { try { sock.close(); } catch (Exception ignored) { } };
        if (android.os.Looper.myLooper() == android.os.Looper.getMainLooper()) new Thread(c, "twinclip-close").start();
        else c.run();
    }
}
