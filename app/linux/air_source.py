"""Read the packaged WGN copy without extraction or URL access."""
import json
from pathlib import Path
from urllib.parse import urlsplit
import zipfile
import zlib


MAX_INDEX = 64 * 1024
MAX_JPEG = 256 * 1024
MAX_TRACK = 35 * 24000 * 2 + 4096


def archive_path():
    root = Path(__file__).resolve().parent
    candidates = (root / "aircheck" / "wgn09.air", root.parent / "assets" / "aircheck" / "wgn09.air")
    return next((path for path in candidates if path.is_file()), candidates[0])


def _text(value, maximum):
    return (isinstance(value, str) and 0 < len(value) <= maximum and bool(value.strip())
            and "\0" not in value and not any(0xd800 <= ord(c) <= 0xdfff for c in value))


def chronicle(path):
    """The notes remain readable even when the optional footage is damaged."""
    try:
        with path.open("rb") as stream:
            raw = stream.read(MAX_INDEX + 1)
        if len(raw) > MAX_INDEX:
            return []
        data = json.loads(raw)
    except (OSError, ValueError, RecursionError):
        return []
    entries = data.get("entries") if isinstance(data, dict) else None
    if not isinstance(entries, list):
        return []
    notes, seen = [], set()
    for entry in entries[:64]:
        if not isinstance(entry, dict) or not all(_text(entry.get(key), 1024 if key == "body" else 140)
                for key in ("id", "when", "place", "status", "title", "body")):
            continue
        if entry["id"] in seen:
            continue
        sources = entry.get("references")
        if not isinstance(sources, list):
            # A user restoring the previous text files can still read them.
            sources = [entry] if _text(entry.get("source"), 140) and _valid_link(entry.get("url")) else []
        refs = []
        for source in sources[:12]:
            if not isinstance(source, dict) or not _text(source.get("source"), 140):
                continue
            if "url" in source and not _valid_link(source["url"]):
                continue
            if not _text(source.get("status", ""), 80):
                continue
            if "note" in source and not _text(source["note"], 1024):
                continue
            ref = {k: source[k] for k in ("status", "source", "url", "note") if k in source}
            if source is not entry and _whole(source.get("frame"), 0, 994):
                ref["frame"] = source["frame"]
            refs.append(ref)
        note = {k: entry[k] for k in ("id", "when", "place", "status", "title", "body")}
        note["references"] = refs
        for key in ("frame", "cover"):
            if _whole(entry.get(key), 0, 994):
                note[key] = entry[key]
        notes.append(note)
        seen.add(entry["id"])
    return notes


def _valid_link(url):
    if not _text(url, 1024) or any(c.isspace() or ord(c) < 32 or c == "\\" for c in url):
        return False
    try:
        parts = urlsplit(url)
        return bool(parts.scheme == "https" and parts.hostname and parts.username is None and parts.port in (None, 443))
    except ValueError:
        return False


def _whole(value, low, high):
    return type(value) is int and low <= value <= high


class AirArchive:
    """Only decode the displayed picture. Never retain all 995 frames as bitmaps."""
    def __init__(self, path):
        if Path(path).stat().st_size > 32*1024*1024:
            raise ValueError("Слишком большой файл записи")
        self.zip = zipfile.ZipFile(path)
        try:
            self.index = json.loads(self._read("index.json", MAX_INDEX))
            self._validate()
            frames = {entry.filename: entry for entry in self.zip.infolist()}
            if len(frames) != self.count + 2 or len(frames) != len(self.zip.infolist()):
                raise ValueError("Повреждён состав архива")
            for number in range(self.count):
                info = frames.get(f"frames/{number:04d}.jpg")
                if info is None or not 1 <= info.file_size <= MAX_JPEG:
                    raise ValueError("В записи отсутствуют кадры")
            self.wave = self._read("audio.wav", MAX_TRACK)
        except Exception:
            self.close()
            raise

    def _read(self, name, maximum):
        try:
            info = self.zip.getinfo(name)
            if info.file_size < 1 or info.file_size > maximum or info.compress_type not in (
                    zipfile.ZIP_DEFLATED, zipfile.ZIP_STORED) or info.flag_bits & 1:
                raise ValueError("Запись содержит повреждённые данные")
            return self.zip.read(info)
        except (KeyError, OSError, EOFError, zipfile.BadZipFile, zlib.error, RuntimeError) as error:
            raise ValueError("Не удалось прочитать запись") from error

    def _validate(self):
        data = self.index
        if not isinstance(data, dict) or type(data.get("version")) is not int or data["version"] != 1:
            raise ValueError("Неизвестный формат записи")
        self.count = data.get("frames")
        self.times = data.get("timeMs")
        self.audio = data.get("audio")
        self.luma = data.get("luma")
        self.lessons = data.get("lessons")
        duration = data.get("durationMs")
        if (not _whole(self.count, 995, 995) or not _whole(duration, 1, 35000)
                or any(not isinstance(a, list) or len(a) != self.count for a in (self.times, self.audio, self.luma))
                or any(not _whole(t, 0, duration - 1) for t in self.times)
                or any(b <= a for a, b in zip(self.times, self.times[1:]))
                or any(not _whole(v, 0, 255) for levels in (self.audio, self.luma) for v in levels)):
            raise ValueError("Повреждён индекс записи")
        if not isinstance(self.lessons, list) or len(self.lessons) != 3 or not _text(data.get("recap"), 1024):
            raise ValueError("Нет пояснений к записи")
        previous = -1
        for lesson in self.lessons:
            if (not isinstance(lesson, dict) or not _whole(lesson.get("frame"), previous + 1, self.count - 1)
                    or not all(_text(lesson.get(k), 1024) for k in ("title", "task", "note"))):
                raise ValueError("Неверные метки записи")
            previous = lesson["frame"]

    def frame(self, number):
        if not _whole(number, 0, self.count-1):
            raise ValueError("Такого кадра нет")
        raw = self._read(f"frames/{number:04d}.jpg", MAX_JPEG)
        if not raw.startswith(b"\xff\xd8") or not raw.endswith(b"\xff\xd9"):
            raise ValueError("Повреждён кадр записи")
        return raw

    def close(self):
        self.zip.close()
        self.wave = b""
