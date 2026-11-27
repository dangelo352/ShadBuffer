r"""Run with Python + lupa; executes the actual Lua in a fake OBS/Win32 environment.
No OBS library/process is loaded, and no capture or real settings are accessed.
Example: $env:PYTHONPATH='D:\ShadBuffer-test-tools'; py -3.12 tests/test_obs_lua_protocol.py
"""
import os
import tempfile
from pathlib import Path
from lupa.luajit21 import LuaRuntime

root = Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix="shadbuffer-lua-") as directory:
    sandbox = Path(directory)
    lua = LuaRuntime(unpack_returned_tuples=True)
    g = lua.globals()
    g.test_path = sandbox.as_posix() + "/"
    g.py_write = lambda path, text: (Path(path).write_text(text, encoding="utf-8") >= 0)
    g.py_read = lambda path: Path(path).read_text(encoding="utf-8") if Path(path).exists() else None
    g.py_exists = lambda path: Path(path).exists()
    g.py_unlink = lambda path: Path(path).unlink(missing_ok=True)
    g.py_replace = lambda a, b: (os.replace(a, b) or 1)
    lua.execute(r"""
        clock = 2000000000
        os.time = function() return clock end
        profile = 'ShadBufferPlus'
        collection = 'ShadBufferPlus'
        recording = false
        calls = {}
        function call(name) calls[name] = (calls[name] or 0) + 1 end
        jit.off = function() end
        package.preload.ffi = function()
            return {
                cdef = function() end,
                new = function() return {} end,
                load = function() return {PlaySoundW=function() error('sound forbidden') end} end,
                C = {
                    GetCurrentProcessId = function() return 42 end,
                    GetForegroundWindow = function() return nil end,
                    MultiByteToWideChar = function(cp, flags, text, n, buffer, size)
                        if buffer then buffer.text = text end
                        return #text + 1
                    end,
                    MoveFileExW = function(a, b, flags) return py_replace(a.text, b.text) end
                }
            }
        end
        function script_path() return test_path end
        obslua = {
            obs_frontend_get_current_profile = function() return profile end,
            obs_frontend_get_current_scene_collection = function() return collection end,
            obs_frontend_replay_buffer_active = function() return true end,
            obs_frontend_recording_active = function() return recording end,
            obs_frontend_streaming_active = function() return false end,
            obs_get_output_source = function() return nil end,
            os_quick_write_utf8_file = function(path, text) return py_write(path, text) end,
            os_quick_read_utf8_file = function(path) return py_read(path) end,
            os_file_exists = function(path) return py_exists(path) end,
            os_unlink = function(path) return py_unlink(path) end,
            obs_data_get_bool = function() return false end,
            obs_data_get_string = function() return '' end,
            obs_frontend_add_event_callback = function(fn) event_callback=fn end,
            obs_frontend_remove_event_callback = function(fn) end,
            timer_add = function(fn, ms) poll=fn end,
            timer_remove = function(fn) end,
            obs_frontend_replay_buffer_save = function() call('save') end,
            obs_frontend_recording_start = function() call('start') end,
            obs_frontend_recording_stop = function() call('stop') end,
            script_log = function() end,
            LOG_WARNING = 2
        }
    """)
    lua.execute((root / "assets/shadbuffer.lua").read_text(encoding="utf-8"))
    command = sandbox / "command.txt"
    status = sandbox / "status.txt"
    ack = sandbox / "command.txt.ack"
    command.write_text("recordstart")
    g.script_load(lua.table())
    assert not command.exists(), "startup must discard stale command"
    assert "protocol=2\n" in status.read_text() and "complete=yes\n" in status.read_text()
    assert "hooked=unknown\n" in status.read_text() and "desktop=unknown\n" in status.read_text()
    passed = 3

    def send(cmd="save", id="a" * 32, expires=2000000010, pid=42, profile="ShadBufferPlus"):
        command.write_text(f"{cmd}\nid={id}\nexpires={expires}\nprofile={profile}\npid={pid}\n")
        g.poll()
        return ack.read_text()

    assert "result=dispatched\n" in send()
    assert g.calls["save"] == 1
    assert "result=dispatched\n" in send() and g.calls["save"] == 1, "duplicate ID reuses ACK without execution"
    assert "result=rejected\n" in send(id="b" * 32, expires=1999999999)
    assert "result=rejected\n" in send(id="c" * 32, pid=99)
    assert "result=rejected\n" in send(id="d" * 32, profile="Unrelated")
    assert g.calls["save"] == 1
    passed += 5
    command.write_text("save")
    g.poll()
    assert g.calls["save"] == 2, "old command format remains supported"
    passed += 1
    assert "result=dispatched\n" in send(cmd="recordstart", id="e" * 32)
    assert "result=dispatched\n" in send(cmd="recordstart", id="f" * 32)
    assert g.calls["start"] == 1, "pending start must not dispatch twice"
    passed += 1
    g.recording = True
    assert "result=rejected\n" in send(cmd="quit", id="1" * 32)
    passed += 1
    assert "result=rejected\n" in send(cmd="unknown", id="2" * 32)
    passed += 1
    lua.execute("obslua.obs_frontend_replay_buffer_save = function() error('simulated API failure') end")
    assert "result=rejected\n" in send(id="3" * 32)
    passed += 1
    g.clock = 2000000002
    g.poll()
    assert "heartbeat=2000000002\n" in status.read_text()
    passed += 1
    g.profile = "Unrelated"
    g.poll()
    g.clock = 2000000003
    g.poll()
    assert "script=off\n" in status.read_text()
    command.write_text("recordstop")
    g.poll()
    assert command.exists() and g.calls["stop"] is None, "profile switch must not control unrelated output"
    passed += 1
    g.script_unload()
    assert "script=off\n" in status.read_text()
    passed += 1
    print(f"PASS {passed} actual-Lua protocol checks with mocked OBS/Win32. No capture launched.")
