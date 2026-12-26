package com.twinclip.app;

import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.Mac;
import javax.crypto.SecretKeyFactory;
import javax.crypto.spec.IvParameterSpec;
import javax.crypto.spec.PBEKeySpec;
import javax.crypto.spec.SecretKeySpec;

/** Keys come from the pairing code. AES-256-CBC, then HMAC-SHA256 over everything. */
final class Crypto {
    private final SecretKeySpec enc, mac;
    final String room, lanTag;
    private final SecureRandom rnd = new SecureRandom();

    static String normalize(String code) {
        return code == null ? "" : code.toUpperCase(java.util.Locale.ROOT).replaceAll("[^A-Z0-9]", "");
    }

    Crypto(String code) throws Exception {
        PBEKeySpec spec = new PBEKeySpec(normalize(code).toCharArray(),
                "twinclip-v1-salt".getBytes(StandardCharsets.US_ASCII), 100000, 640);
        byte[] k = SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(spec).getEncoded();
        enc = new SecretKeySpec(k, 0, 32, "AES");
        mac = new SecretKeySpec(k, 32, 32, "HmacSHA256");
        room = hex(k, 64, 16);
        byte[] t = MessageDigest.getInstance("SHA-256").digest(("lan" + room).getBytes(StandardCharsets.US_ASCII));
        lanTag = hex(t, 0, 8);
    }

    static String hex(byte[] b, int off, int n) {
        StringBuilder s = new StringBuilder();
        for (int i = 0; i < n; i++) s.append(String.format(java.util.Locale.ROOT, "%02x", b[off + i] & 255));
        return s.toString();
    }

    byte[] seal(byte[] plain) throws Exception {
        byte[] iv = new byte[16];
        rnd.nextBytes(iv);
        Cipher c = Cipher.getInstance("AES/CBC/PKCS5Padding");
        c.init(Cipher.ENCRYPT_MODE, enc, new IvParameterSpec(iv));
        byte[] ct = c.doFinal(plain);
        byte[] out = new byte[1 + 16 + ct.length + 32];
        out[0] = 1;
        System.arraycopy(iv, 0, out, 1, 16);
        System.arraycopy(ct, 0, out, 17, ct.length);
        Mac m = Mac.getInstance("HmacSHA256");
        m.init(mac);
        m.update(out, 0, 17 + ct.length);
        System.arraycopy(m.doFinal(), 0, out, 17 + ct.length, 32);
        return out;
    }

    /** Returns null for anything that was not made with our key. */
    byte[] open(byte[] in) {
        try {
            if (in.length < 65 || in[0] != 1) return null;
            int body = in.length - 32;
            Mac m = Mac.getInstance("HmacSHA256");
            m.init(mac);
            m.update(in, 0, body);
            if (!MessageDigest.isEqual(m.doFinal(), Arrays.copyOfRange(in, body, in.length))) return null;
            Cipher c = Cipher.getInstance("AES/CBC/PKCS5Padding");
            c.init(Cipher.DECRYPT_MODE, enc, new IvParameterSpec(in, 1, 16));
            return c.doFinal(in, 17, body - 17);
        } catch (Exception e) {
            return null;
        }
    }
}
