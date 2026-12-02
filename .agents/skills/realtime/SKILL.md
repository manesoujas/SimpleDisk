---
name: realtime
description: Use when building live features such as chat, notifications, presence, collaborative editing, live dashboards, multiplayer or streaming AI responses with WebSockets, Server-Sent Events, WebRTC, CRDTs or managed services (Pusher, Ably, Supabase Realtime, Liveblocks, PartyKit).
---

# Realtime Systems

## Pick the transport
| Need | Use |
|------|-----|
| Server → client updates only (feeds, notifications, **LLM token streaming**) | **SSE** (plain HTTP, auto-reconnect, works through proxies) |
| Bidirectional, low latency (chat, games, collaboration) | **WebSockets** |
| Peer-to-peer audio, video or data | **WebRTC** (with a TURN server) |
| Occasional updates, simple infrastructure | Polling or long-polling. Don't over-engineer |
| You don't want to run socket infrastructure | Managed: Ably, Pusher, Supabase Realtime, Liveblocks, PartyKit, Cloudflare Durable Objects |

Serverless platforms often can't hold sockets open, so check before you choose.

## Protocol design
- Use typed, versioned message envelopes, `{ type, id, ts, payload }`, validated on both ends.
- Give messages IDs and make handlers **idempotent**, because reconnects cause duplicates. Use sequence
  numbers per channel so clients can detect gaps and resync.
- Authenticate at connect time (a short-lived token, not a cookie alone for cross-site), and
  **authorise every subscription and message** per channel.
- Send heartbeats (ping/pong) to detect dead connections and close idle ones.

## Client resilience
Reconnect with exponential backoff and jitter. On reconnect, **resubscribe and fetch the missed state**
("give me events since seq N", or refetch a snapshot). Queue outgoing messages while offline. Show
connection state in the UI ("Reconnecting…").

## Scaling
One server is easy; two need a **pub/sub backplane** (Redis pub/sub or streams, NATS, Postgres
LISTEN/NOTIFY for small scale) so a message reaches sockets on any instance. Use sticky sessions only if
the protocol needs them. Apply backpressure: cap per-connection buffers and drop or close slow consumers.
Rate-limit messages per user.

## Collaboration and presence
Use **CRDTs** (Yjs, Automerge) or a managed service (Liveblocks) for concurrent editing instead of
hand-rolled operational transforms. Presence (cursors, who's online) is ephemeral state with a TTL, not
database rows.

## Testing
Unit-test message handlers as pure functions. Integration-test with two real clients (for example two
Playwright pages or two ws clients) for ordering, reconnect-and-resync, auth rejection on a forbidden
channel, and duplicate delivery. Load-test concurrent connections and fan-out (k6 has WebSocket support)
before launch.
