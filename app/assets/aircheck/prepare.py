"""Reproduce the WGN reference monitor offline, from the specified Commons file.

FFmpeg is a maintainer tool only. Both clients read the same random-access
JPEGs, original audio timeline and observed signal levels without a codec pack.
"""
import argparse
import array
import hashlib
import io
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import wave
import zipfile


SOURCE = "840aa371bede576eae925793e600d6cd9b647ed0f608880baa35ceb8a46b7224"
RATE = 24000
COUNT = 995


def read_levels(path, pcm):
    # The central crop is for measuring picture level only. The viewable
    # recording retains the full 4:3 frame and its original credit.
    readings = re.findall(r"^frame:(\d+)\s+pts:(\d+)\s+pts_time:[^\n]+\nlavfi.signalstats.YAVG=([\d.]+)",
                          path.read_text(encoding="utf-8"), flags=re.M)
    if [int(v[0]) for v in readings] != list(range(COUNT)):
        raise ValueError("Unexpected video timebase or decoded frame count")
    times = [int(p) for _, p, _ in readings]
    luma = [round(float(y)) for _, _, y in readings]
    samples = array.array("h", pcm)
    if sys.byteorder == "big":
        samples.byteswap()
    length = round(len(samples)*1000/RATE)
    bounds = [round(t*RATE/1000) for t in times] + [len(samples)]
    peaks = [max(map(abs, samples[a:b])) for a, b in zip(bounds, bounds[1:])]
    # Linear peak, not perceived loudness. Leave the sound itself unnormalised.
    peak = max(peaks)
    audio = [round(s*255/peak) for s in peaks]
    first = next(i for i, y in enumerate(luma) if y >= 48)
    out = next(i for i in range(first+1, COUNT) if luma[i] < 48)
    impulse = max(range(first), key=peaks.__getitem__)
    if (length, impulse, first, out, times[first], times[out]) != (33226, 149, 287, 783, 9590, 26140):
        raise ValueError("Timing differs from the verified master")
    return dict(version=1, sourceSha256=SOURCE, durationMs=length, frames=COUNT,
                timeMs=times, audio=audio, luma=luma,
                lessons=[
                    dict(title="Импульс", frame=impulse,
                         task="Пока экран чёрный, найдите самый высокий пик звука перед появлением картинки.",
                         note="На 5-й секунде слышен щелчок. В центре кадра ещё темно."),
                    dict(title="Врезка", frame=first,
                         task="Найдите первый кадр, на котором чёрный экран сменяется изображением. Это метка IN.",
                         note="На экране появилась маска. Слышен гул, слов не разобрать."),
                    dict(title="Возврат", frame=out,
                         task="Поставьте OUT на первом тёмном кадре после врезки. Этот кадр уже не входит в неё.",
                         note="Кадр 782 завершает врезку. Дальше на этой копии снова темно.")],
                recap="496 кадров  ·  16,55 с от IN до OUT. Это время видимого изображения в архивном файле.")


def build(source, dest):
    if hashlib.sha256(source.read_bytes()).hexdigest() != SOURCE:
        raise ValueError("Expected the archived WGN source with the documented SHA-256")
    with tempfile.TemporaryDirectory() as work:
        root = Path(work)
        subprocess.run(["ffmpeg", "-nostdin", "-v", "warning", "-i", str(source.resolve()),
                        "-map", "0:v:0", "-vf", "crop=560:408:40:24,signalstats,metadata=print:key=lavfi.signalstats.YAVG:file=y.log",
                        "-fps_mode", "passthrough", "-an", "-f", "null", "-",
                        "-map", "0:v:0", "-vf", "scale=480:360:flags=lanczos,format=yuvj420p",
                        "-fps_mode", "passthrough", "-q:v", "9", "-an", "-start_number", "0", "%04d.jpg",
                        "-map", "0:a:0", "-vn", "-ac", "1", "-ar", str(RATE), "-f", "s16le", "sound.pcm"],
                       check=True, cwd=root)
        pcm = (root/"sound.pcm").read_bytes()
        header = read_levels(root/"y.log", pcm)
        encoded = json.dumps(header, ensure_ascii=False, separators=(",", ":")).encode()
        sound = io.BytesIO()
        with wave.open(sound, "wb") as track:
            track.setparams((1, 2, RATE, 0, "NONE", "NONE"))
            track.writeframes(pcm)
        with zipfile.ZipFile(dest, "w") as archive:
            def add(name, data):
                info = zipfile.ZipInfo(name, (1987, 11, 22, 21, 14, 0))
                archive.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=8)
            add("index.json", encoded)
            add("audio.wav", sound.getvalue())
            for i in range(COUNT):
                add(f"frames/{i:04d}.jpg", (root/f"{i:04d}.jpg").read_bytes())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    build(args.source, args.destination)
