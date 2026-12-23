"""Rebuild original paper-and-ink chat cues (stdlib only; deterministic PCM WAV)."""
import math
from pathlib import Path
import random
import struct
import wave

RATE = 44100
ROOT = Path(__file__).resolve().parents[1] / "assets" / "audio" / "ui"


def paper(samples, seed, duration, strength):
    rng = random.Random(seed)
    low = smooth = 0.0
    for i in range(min(len(samples), int(duration * RATE))):
        t = i / RATE
        noise = rng.uniform(-1, 1)
        low += 0.025 * (noise - low)
        smooth += 0.10 * (noise - smooth)
        # Darker, quieter fibres with slow movement rather than a rapid scratch.
        fibres = smooth - low
        envelope = math.sin(math.pi * t / duration) ** 1.7
        flutter = 0.65 + 0.10 * math.sin(2 * math.pi * 8 * t) + 0.06 * math.sin(2 * math.pi * 13 * t + 1)
        samples[i] += strength * fibres * envelope * flutter


def drop(samples, start, frequency, strength):
    phase = 0.0
    for i in range(int(start * RATE), len(samples)):
        t = i / RATE - start
        # Fast liquid pitch fall into a soft inkwell resonance, no sharp click.
        phase += 2 * math.pi * frequency * (1 + 0.65 * math.exp(-t / 0.016)) / RATE
        envelope = (1 - math.exp(-t / 0.004)) * math.exp(-t / 0.055)
        tone = math.sin(phase) + 0.18 * math.sin(2.71 * phase) * math.exp(-t / 0.025)
        samples[i] += strength * envelope * tone


def write(name, samples):
    # Match energy across the pair and leave headroom. Fade both edges to zero.
    for i in range(len(samples)):
        samples[i] *= min(1, i / (RATE * 0.005), (len(samples) - 1 - i) / (RATE * 0.025))
    rms = math.sqrt(sum(x * x for x in samples) / len(samples))
    gain = min(10 ** (-25 / 20) / rms, 0.65 / max(abs(x) for x in samples))
    pcm = [round(x * gain * 32767) for x in samples]
    ROOT.mkdir(parents=True, exist_ok=True)
    with wave.open(str(ROOT / name), "wb") as output:
        output.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        output.writeframes(struct.pack("<" + "h" * len(pcm), *pcm))
    print(f"{name}: {len(samples) / RATE:.2f}s, RMS -25 dBFS, peak {max(abs(x) for x in pcm) / 32767:.3f}")


def main():
    local = [0.0] * int(0.40 * RATE)
    paper(local, 821, 0.25, 0.27)
    drop(local, 0.085, 1174.66, 0.30)
    write("chat-local.wav", local)
    party = [0.0] * int(0.46 * RATE)
    paper(party, 822, 0.32, 0.22)
    drop(party, 0.075, 783.99, 0.31)
    drop(party, 0.205, 587.33, 0.29)
    write("chat-party.wav", party)


if __name__ == "__main__":
    main()
