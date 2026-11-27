# OBS protocol reliability tests

Run `powershell -NoProfile -ExecutionPolicy Bypass -File tests/run-obs-protocol-tests.ps1`.
This builds net48 against test doubles, runs 19 checks including four concurrent sender processes,
and removes only its verified, uniquely named temporary directory in a finally block.

Run `python tests/test_obs_lua_protocol.py` with the optional `lupa` package installed.
It executes the actual script using LuaJIT 2.1 with mocked OBS/Win32, tests 16 cases,
and uses Python TemporaryDirectory cleanup. It never loads OBS libraries or launches OBS.

Protocol 2 keeps the legacy command word first, then id, expires (Unix seconds), profile,
and pid. command.txt.ack contains the matching id and result=dispatched or rejected.
A dispatch ACK does not mean that an asynchronous recording, screenshot, or replay file
has completed. A timeout is ambiguous and is never automatically retried. The backend
remembers the most recent command ID; this is not a durable exactly-once queue.
Cooperating new clients serialize read/dispatch/state observation with a per-path,
session-local named mutex. Old senders do not participate in this lock.

Status is atomically replaced, includes a one-second heartbeat and complete=yes marker,
and becomes stale after five seconds. PID, profile and collection must match for protocol 2.
Legacy status is accepted as legacy-unverified; old scripts cannot provide heartbeat,
identity, command expiry, or correlated ACK guarantees. No FPS/drop/quality statistics
are inferred. Hook state and applied desktop fallback are nullable observations, not
verification that frames contain a game. SetRecording is idempotent by desired state;
automation must separately track ownership to avoid stopping a manually started recording.

Live OBS capture, encoding quality, elevated/non-elevated mutex access, and live output
finalization are not tested. Graceful close uses the script (which rejects active recording,
pending recording starts and streaming); restart never automatically force-kills OBS.
The explicit emergency ForceEnd API is restricted to an identified managed, non-recording
backend and can still fail on an elevated process; it is not used by normal restart.
