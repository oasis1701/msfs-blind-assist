---
paths:
  - "MSFSBlindAssist/SimConnect/Coherent*.cs"
  - "MSFSBlindAssist/SimConnect/*/Coherent*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*Coherent*.cs"
  - "MSFSBlindAssist/MSFSBlindAssist.csproj"
  - "MSFSBlindAssist/Resources/coherent-*.js"
---
# Coherent debugger client rules

Loaded when Claude reads matching code. Background: docs/tooling.md. Full text of each rule: docs/invariants/coherent-clients.md.

- [A380C-2] Every Coherent client's `EnsureConnected` must re-install the agent on a still-open socket instead of reconnecting, and Abort+Dispose any existing socket before `ConnectAsync`; skipping either loses the page for the process. Full: docs/invariants/coherent-clients.md#a380c-2
- [A380C-3] A public on-demand scrape competing with a background `RunLoop` must be serialized by its own `_connectLock`, or never connect (it uses only the loop's socket, as `CoherentBbs757TabletClient.ScrapeAsync` does); `_sendLock` covers only `SendAsync`, not connection setup. Full: docs/invariants/coherent-clients.md#a380c-3
- [HS-4] Every `Resources\coherent-*.js` agent script needs its own explicit `<None Update=...>` entry in `MSFSBlindAssist.csproj`: the build does not wildcard-copy `Resources\`, and each client reads its script from the output folder's `Resources` at run time, so a missing entry fails only in the sim. Full: docs/invariants/coherent-clients.md#hs-4
- [COH-1] A Coherent client's `RunLoop` stops only on its own shutdown (`CoherentConnectionHealth.IsShutdown`: an `OperationCanceledException` with its token cancelled), never on a bare `OperationCanceledException`: .NET throws one when a send fails on a socket the sim dropped, which ended `CoherentPmdgEfbClient`'s loop for the session. Full: docs/invariants/coherent-clients.md#coh-1
- [COH-2] `CoherentPmdgEfbClient.Stop` never waits: `CloseThenDrop` sends the close frame off the caller's thread, within 300 ms, then aborts the socket and frees its page claim; its receive loop takes no token (cancelling one aborts the socket before the close leaves). Exit waits once, last, in `FinishCloses`. Full: docs/invariants/coherent-clients.md#coh-2

Mirrored from troubleshooting.md (it governs every Coherent client in SimConnect/Coherent*.cs; change it there and here together):
- [DBG-9] Coherent GT allows only ONE inspector socket per page for ANY aircraft using it — never open a second client against a view another client already holds; share the connection. Full: docs/invariants/troubleshooting.md#dbg-9
