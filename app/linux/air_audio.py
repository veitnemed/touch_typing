"""Short local PCM track. Device discovery, writes and release stay off the UI."""
from io import BytesIO
import os
from pathlib import Path
from threading import Lock, Thread
import time
import wave


class AirAudio:
    """One device owner, one pending position. A seek supersedes an old start."""
    RATE = 24000

    def __init__(self, wav_bytes):
        self._data = b""
        self._lock = Lock()
        self._request = self._worker = None
        self.failed = False
        if not isinstance(wav_bytes, (bytes, bytearray)) or len(wav_bytes) > 35*self.RATE*2 + 4096:
            return
        try:
            with wave.open(BytesIO(wav_bytes), "rb") as track:
                if ((track.getnchannels(), track.getframerate(), track.getsampwidth()) != (1, self.RATE, 2)
                        or not 0 < track.getnframes() <= 35*self.RATE):
                    return
                samples = track.readframes(track.getnframes())
                if len(samples) == track.getnframes()*2:
                    self._data = samples
        except (wave.Error, EOFError, ValueError, TypeError):
            pass

    @staticmethod
    def _backend():
        # autoaudiosink can silently substitute a fake device, or spend several
        # seconds probing servers on a machine without an audio session.
        runtime = Path(os.environ.get("XDG_RUNTIME_DIR") or f"/run/user/{os.getuid()}")
        if not (os.environ.get("PULSE_SERVER") or os.environ.get("PIPEWIRE_REMOTE")
                or (runtime / "pulse/native").is_socket() or (runtime / "pipewire-0").is_socket()
                or any(Path("/dev/snd").glob("pcm*p"))):
            raise OSError("No audio session")
        import gi
        gi.require_version("Gst", "1.0")
        from gi.repository import Gst
        Gst.init(None)
        return Gst

    def play(self, ms):
        with self._lock:
            self._request = None
            self.failed = False
            if (not self._data or isinstance(ms, bool) or not isinstance(ms, (int, float))
                    or not 0 <= ms < round(len(self._data)*1000/(2*self.RATE))):
                return False
            self._request = (time.monotonic(), ms, self._data)
            if self._worker is None:
                self._worker = Thread(target=self._serve, name="archive-pcm", daemon=True)
                try:
                    self._worker.start()
                except RuntimeError:
                    self._worker = self._request = None
                    return False
            return True

    def _serve(self):
        while True:
            with self._lock:
                request = self._request
                if request is None:
                    self._worker = None
                    return
            try:
                success = self._stream(request)
            except Exception:
                # Missing Gst, a lost session or an unplugged device must not
                # prevent reading the recording or measuring its waveform.
                success = False
            with self._lock:
                if self._request is request:
                    self.failed = not success
                    self._request = None

    def _stream(self, request):
        gst = self._backend()
        if self._request is not request:
            return True
        pipeline = gst.parse_launch(
            "appsrc name=pcm format=time caps=audio/x-raw,format=S16LE,channels=1,rate=24000,layout=interleaved "
            "! audioconvert ! audioresample ! autoaudiosink")
        try:
            if pipeline.set_state(gst.State.PLAYING) == gst.StateChangeReturn.FAILURE:
                return False
            # The video clock is authoritative. Compensate for device startup.
            stamp, ms, data = request
            offset = 2*round((ms/1000 + max(0, time.monotonic() - stamp))*self.RATE)
            if self._request is not request or offset >= len(data):
                return True
            buf = gst.Buffer.new_wrapped(data[offset:])
            buf.pts = 0
            buf.duration = (len(data)-offset)*gst.SECOND//(self.RATE*2)
            source = pipeline.get_by_name("pcm")
            if (source.emit("push-buffer", buf) != gst.FlowReturn.OK or
                    source.emit("end-of-stream") != gst.FlowReturn.OK):
                return False
            bus = pipeline.get_bus()
            while self._request is request and time.monotonic() - stamp < 36:
                msg = bus.timed_pop_filtered(20*gst.MSECOND, gst.MessageType.EOS | gst.MessageType.ERROR)
                if msg is not None:
                    return msg.type == gst.MessageType.EOS
            return True
        finally:
            pipeline.set_state(gst.State.NULL)

    def stop(self):
        with self._lock:
            self._request = None

    def close(self):
        with self._lock:
            self._request = None
            self._data = b""
