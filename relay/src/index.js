// TwinClip relay. It passes sealed messages between the two devices in a room.
// It has no key, so it cannot read them, and it stores nothing.
import { DurableObject } from "cloudflare:workers";

const MAX_BYTES = 1 << 20;
const MAX_SOCKETS = 4;

export default {
  async fetch(req, env) {
    const m = new URL(req.url).pathname.match(/^\/r\/([0-9a-f]{32})$/);
    if (!m) return new Response("twinclip relay ok");
    if (req.headers.get("Upgrade") !== "websocket") return new Response("websocket only", { status: 426 });
    return env.ROOM.get(env.ROOM.idFromName(m[1])).fetch(req);
  },
};

export class Room extends DurableObject {
  constructor(ctx, env) {
    super(ctx, env);
    // Answered by Cloudflare itself, so an idle room costs nothing.
    ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
  }

  async fetch() {
    const open = this.ctx.getWebSockets();
    // A phone that changed network leaves a dead socket behind: make room by closing the oldest.
    if (open.length >= MAX_SOCKETS) {
      const age = (w) => w.deserializeAttachment()?.at ?? 0;
      open.sort((a, b) => age(a) - age(b));
      for (const w of open.slice(0, open.length - MAX_SOCKETS + 1)) w.close(1001, "replaced");
    }
    const [client, server] = Object.values(new WebSocketPair());
    this.ctx.acceptWebSocket(server);
    server.serializeAttachment({ at: Date.now() });
    return new Response(null, { status: 101, webSocket: client });
  }

  webSocketMessage(from, data) {
    if (typeof data === "string") return;
    if (data.byteLength > MAX_BYTES) return from.close(1009, "too big");
    for (const w of this.ctx.getWebSockets()) {
      if (w !== from) try { w.send(data); } catch {}
    }
  }

  webSocketClose(ws) { try { ws.close(); } catch {} }
  webSocketError(ws) { try { ws.close(); } catch {} }
}
