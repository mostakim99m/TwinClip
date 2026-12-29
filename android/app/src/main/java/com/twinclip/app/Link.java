package com.twinclip.app;

import java.io.BufferedInputStream;
import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.IOException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.NetworkInterface;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;

/**
 * Phone side of the bridge. The phone listens on the Wi-Fi and the PC connects to it, so Windows never
 * needs a firewall exception. The relay connection stays open as the way out when the Wi-Fi path is gone.
 */
final class Link {
    static final int UDP = 47820, TCP = 47821, OFF = 0, LAN = 1, NET = 2;

    interface Events {
        void onText(String text);
        void onWant();
        void onStatus(int route);
        void onRelay(String url);
        void onDelivered(String text);
    }

    private static final class Conn {
        Socket s;
        DataOutputStream out;
        void close() { try { s.close(); } catch (IOException ignored) { } }
    }

    private static final class Pending {
        Msg m;
        long next, wait = 2500;
        int tries;
    }

    private final Crypto crypto;
    private final Events ev;
    private final int udpPort, tcpPort;
    private volatile String relay;
    private volatile boolean run = true;
    private volatile Conn lan;
    private volatile WsClient ws;
    private volatile long netSeen;
    private volatile int route = -1;
    private ServerSocket server;
    private DatagramSocket udp;
    private final Object wake = new Object();
    private int retry;
    private final LinkedHashMap<String, Pending> pending = new LinkedHashMap<>();
    private final LinkedHashSet<String> seen = new LinkedHashSet<>();

    Link(Crypto c, String relay, Events ev) { this(c, relay, ev, UDP, TCP); }

    Link(Crypto c, String relay, Events ev, int udpPort, int tcpPort) {
        crypto = c;
        this.relay = relay == null ? "" : relay;
        this.ev = ev;
        this.udpPort = udpPort;
        this.tcpPort = tcpPort;
    }

    void start() {
        thread("lan", this::serve);
        thread("find", this::answer);
        thread("relay", this::relayLoop);
        thread("tick", this::tick);
    }

    private void thread(String n, Runnable r) {
        // the long-running loops start again after an unexpected error instead of taking the app down
        boolean loop = n.equals("lan") || n.equals("find") || n.equals("relay") || n.equals("tick");
        Runnable safe = () -> {
            while (true) {
                try { r.run(); return; }
                catch (RuntimeException e) {
                    Hub.keepCrash(Thread.currentThread(), e);
                    if (!loop || !run) return;
                    nap(3000);
                }
            }
        };
        Thread t = new Thread(safe, "twinclip-" + n);
        t.setDaemon(true);
        t.start();
    }

    void stop() {
        run = false;
        Conn c = lan;
        if (c != null) c.close();
        try { if (server != null) server.close(); } catch (IOException ignored) { }
        if (udp != null) udp.close();
        kick();
    }

    int route() { return Math.max(route, 0); }

    /** Pass an empty address to stay off the internet. */
    void setRelay(String url) {
        String u = url == null ? "" : url;
        if (u.equals(relay)) return;
        relay = u;
        kick();
    }

    /** Call when the network changes or the screen comes on: drop the old relay socket and dial again now. */
    void kick() {
        WsClient w = ws;
        if (w != null) w.close();
        synchronized (wake) { retry = 0; wake.notifyAll(); }
    }

    void dropLan() {
        Conn c = lan;
        if (c != null) c.close();
    }

    void sendText(String text) {
        Pending p = new Pending();
        p.m = new Msg('T', "ph", text);
        p.next = System.currentTimeMillis() + p.wait;
        synchronized (pending) {
            pending.put(p.m.id, p);
            if (pending.size() > 50) pending.remove(pending.keySet().iterator().next());
        }
        thread("send", () -> push(p.m, false));
    }

    void reply(String text) { thread("send", () -> push(new Msg('R', "ph", text), false)); }

    private void push(Msg m, boolean preferNet) {
        try {
            byte[] b = crypto.seal(m.bytes());
            if (preferNet && ws != null) { viaNet(b); return; }
            if (!viaLan(lan, b)) viaNet(b);
        } catch (Exception ignored) { }
    }

    private boolean viaLan(Conn c, byte[] b) {
        if (c == null) return false;
        try {
            synchronized (c) {
                c.out.writeInt(b.length);
                c.out.write(b);
                c.out.flush();
            }
            return true;
        } catch (IOException e) {
            c.close();
            return false;
        }
    }

    private boolean viaNet(byte[] b) {
        WsClient w = ws;
        if (w == null) return false;
        try { w.send(2, b); return true; } catch (IOException e) { w.close(); return false; }
    }

    private void serve() {
        while (run) {
            try {
                server = new ServerSocket();
                server.setReuseAddress(true);
                server.bind(new InetSocketAddress(tcpPort));
                while (run) {
                    Socket s = server.accept();
                    thread("conn", () -> talk(s));
                }
            } catch (IOException e) {
                nap(3000);
            }
        }
    }

    private void talk(Socket s) {
        Conn c = new Conn();
        c.s = s;
        try {
            s.setTcpNoDelay(true);
            s.setSoTimeout(10000);
            c.out = new DataOutputStream(s.getOutputStream());
            DataInputStream in = new DataInputStream(new BufferedInputStream(s.getInputStream()));
            boolean ok = false;
            while (run) {
                int n = in.readInt();
                if (n < 65 || n > (ok ? 1 << 20 : 4096)) break;
                byte[] b = new byte[n];
                in.readFully(b);
                Msg m = read(b);
                if (m == null) { if (ok) continue; else break; }
                if (!ok) {
                    ok = true;
                    s.setSoTimeout(55000);
                    Conn old = lan;
                    lan = c;
                    if (old != null) old.close();
                    viaLan(c, crypto.seal(hello().bytes()));
                    status();
                }
                handle(m, c);
            }
        } catch (Exception ignored) { }
        c.close();
        if (lan == c) lan = null;
        status();
    }

    /** Answers the PC's "who is there" broadcast. */
    private void answer() {
        while (run) {
            try {
                udp = new DatagramSocket(null);
                udp.setReuseAddress(true);
                udp.bind(new InetSocketAddress(udpPort));
                byte[] ask = ("TWC1?" + crypto.lanTag).getBytes(StandardCharsets.US_ASCII);
                byte[] tell = ("TWC1!" + crypto.lanTag + tcpPort).getBytes(StandardCharsets.US_ASCII);
                byte[] buf = new byte[256];
                while (run) {
                    DatagramPacket p = new DatagramPacket(buf, buf.length);
                    udp.receive(p);
                    if (new String(buf, 0, p.getLength(), StandardCharsets.US_ASCII)
                            .equals(new String(ask, StandardCharsets.US_ASCII)))
                        udp.send(new DatagramPacket(tell, tell.length, p.getAddress(), p.getPort()));
                }
            } catch (IOException e) {
                if (udp != null) udp.close();
                nap(3000);
            }
        }
    }

    private void relayLoop() {
        while (run) {
            String url = relay;
            WsClient w = null;
            if (!url.isEmpty()) {
                try {
                    w = new WsClient(url, "/r/" + crypto.room);
                    if (!run || !url.equals(relay)) { w.close(); continue; }
                    w.timeout(150000);
                    ws = w;
                    retry = 0;
                    w.send(2, crypto.seal(hello().bytes()));
                    status();
                    while (run) {
                        Msg m = read(w.read());
                        if (m == null) continue;
                        netSeen = System.currentTimeMillis();
                        handle(m, null);
                        status();
                    }
                } catch (Exception ignored) { }
                if (w != null) w.close();
                ws = null;
                netSeen = 0;
                status();
            }
            synchronized (wake) {
                if (!run) return;
                if (!url.equals(relay)) continue;
                long ms = url.isEmpty() ? 600000 : Math.min(60000, 1000L << Math.min(retry++, 6));
                try { wake.wait(ms); } catch (InterruptedException ignored) { }
            }
        }
    }

    private void tick() {
        long lastPing = 0;
        while (run) {
            nap(500);
            long now = System.currentTimeMillis();
            WsClient w = ws;
            if (w != null && now - lastPing > 50000) {
                lastPing = now;
                try { w.send(1, "ping".getBytes(StandardCharsets.US_ASCII)); } catch (IOException e) { w.close(); }
            }
            if (lan != null || w != null) flush(now, false);
            status();
        }
    }

    private void flush(long now, boolean force) {
        List<Pending> due = new ArrayList<>();
        synchronized (pending) {
            for (Pending p : pending.values())
                if (force || p.next <= now) {
                    p.tries++;
                    p.wait = Math.min(60000, p.wait * 2);
                    p.next = now + p.wait;
                    due.add(p);
                }
        }
        for (Pending p : due) push(p.m, !force && p.tries % 2 == 1);
    }

    private Msg read(byte[] b) {
        byte[] plain = b.length == 0 ? null : crypto.open(b);
        Msg m = plain == null ? null : Msg.parse(plain);
        return m == null || !m.from.equals("pc") || Math.abs(System.currentTimeMillis() - m.ts) > 172800000L ? null : m;
    }

    private Msg hello() {
        StringBuilder ips = new StringBuilder();
        try {
            for (NetworkInterface n : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                if (!n.isUp() || n.isLoopback()) continue;
                for (InetAddress a : Collections.list(n.getInetAddresses()))
                    if (a instanceof Inet4Address && a.isSiteLocalAddress())
                        ips.append(ips.length() > 0 ? "," : "").append(a.getHostAddress());
            }
        } catch (Exception ignored) { }
        return new Msg('H', "ph", ips + "|" + tcpPort);
    }

    private void handle(Msg m, Conn c) {
        switch (m.type) {
            case 'H':
                if (!m.text.isEmpty()) ev.onRelay(m.text);
                if (c == null) push2(hello2(), null);
                flush(System.currentTimeMillis(), true);
                break;
            case 'P': push2(new Msg('O', "ph", ""), c); break;
            case 'A':
                Pending p;
                synchronized (pending) { p = pending.remove(m.text); }
                if (p != null) ev.onDelivered(p.m.text);
                break;
            case 'T':
                push2(new Msg('A', "ph", m.id), c);
                if (fresh(m.id)) ev.onText(m.text);
                break;
            case 'G': if (fresh(m.id)) ev.onWant(); break;
            default: break;
        }
    }

    /** An 'O' that also carries our addresses, so two hellos never answer each other for ever. */
    private Msg hello2() { return new Msg('O', "ph", hello().text); }

    private void push2(Msg m, Conn c) {
        try {
            byte[] b = crypto.seal(m.bytes());
            if (c != null) viaLan(c, b); else viaNet(b);
        } catch (Exception ignored) { }
    }

    private boolean fresh(String id) {
        synchronized (seen) {
            if (!seen.add(id)) return false;
            if (seen.size() > 1000) seen.remove(seen.iterator().next());
            return true;
        }
    }

    private void status() {
        int r = lan != null ? LAN : ws != null && System.currentTimeMillis() - netSeen < 130000 ? NET : OFF;
        synchronized (this) {
            if (r == route) return;
            route = r;
        }
        ev.onStatus(r);
    }

    private static void nap(long ms) { try { Thread.sleep(ms); } catch (InterruptedException ignored) { } }
}
