---
name: pmr-net
description: Implement, debug, or review the installed PMR Net module for remote HTTP requests and WebSocket clients. Do not use for LAN multiplayer or synchronized game objects.
---

# PMR Net

Treat `Runtime/PMR_NetMgr.cs`, `Runtime/PMR_WebSocketClient.cs`, and `Runtime/PMR_NetEventTypes.cs` as authoritative. This module handles remote HTTP/WebSocket communication; use the LocalNet Skill for host/client gameplay networking.

## HTTP

- Build requests through `PMR_NetMgr.Http` or `Http.Create(baseUrl)`, configure headers, parameters, body, timeout, and retry policy, attach success/failure callbacks, then send.
- Network failures may retry; HTTP status failures retry only when the request opts in. Preserve final response status, body/raw bytes, error, and retry count.
- `PendingHttpCount` must be decremented on every terminal path when request execution changes.

## WebSocket

- Connections are keyed by URL. Connecting the same URL replaces the old client, so do not model two independent sessions with an identical URL through one manager.
- Attach callbacks before connect, send only through the registered URL, and ensure disconnect/disposal closes clients and releases event handlers.

## Verification

Test success, HTTP error, transport error, timeout, retry exhaustion, text/binary bodies, URL parameter encoding, WebSocket open/message/error/close, duplicate URL replacement, and framework disposal.
