---
name: pmr-local-net
description: Implement, configure, debug, or review the installed PMR LocalNet module, including host/client transport, typed messages, room discovery, synchronized objects, RPC, SyncVar, and network optimization.
---

# PMR LocalNet

Start with `Runtime/PMR_LocalNetMgr.cs` for transport and typed messaging, and `Runtime/PMR_NetworkSync.cs` plus `Runtime/PMR_NetMonoBehaviour.cs` for synchronized objects. Inspect authority, host/client branches, serialization, message IDs, and cleanup together.

## Protocol Rules

- Assign the same explicit `ushort` message ID on both peers. Avoid NetworkSync IDs `10-14` and framework control IDs `0xFFF0-0xFFFE`.
- Do not assume automatic IDs are stable across different registration orders.
- `PMR_NetSerializer` is reflection-free. Register a binary codec with `PMR_NetSerializer.Register<T>` for deterministic binary payloads; unregistered DTO roots fall back to `JsonUtility`. Verify RPC arguments and synchronized collection elements independently.
- Several payload lengths use `ushort`; keep each encoded item below 65536 bytes unless the protocol is deliberately revised on both ends.

## Runtime Boundaries

- `ITransport` implementations cover TCP, UDP, KCP, and WebSocket. The WebSocket Host path is currently not a complete server implementation.
- Stable scene objects need stable network identities. Register RPC delegates with `PMR_NetMonoBehaviour.RegisterRpc` and SyncVar accessors/hooks with `RegisterSyncVar` before instances awaken; runtime attributes are not scanned.
- Room discovery and room membership are separate from transport connection state; shut both down explicitly.

## Verification

Use separate Host and Client processes. Verify connect/disconnect/reconnect, handshake and heartbeat timeout, reliable and unreliable messages, explicit IDs, spawn/despawn, authority rejection, SyncVar/RPC round trips, scene transitions, room discovery, batching/compression thresholds, and reverse-order cleanup.
