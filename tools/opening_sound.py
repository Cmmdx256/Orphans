"""Makes Models/Opening.wav, all that is heard of the line under the opening title except the laugh.

    python tools/opening_sound.py pen.wav click.wav touch.txt Models/Opening.wav

pen.wav, click.wav: the two recordings as 48 kHz mono PCM16. touch.txt: OpeningInk.Touch, one "stroke when speed weight" a line.
The pen is cut into its own strokes, and every stroke of the line gets one of them, as long and as hard as it is drawn.
Everything wet is made here. The times are those of OpeningInk.cs; tests/OpeningTests.cs holds the two together."""
import sys
import numpy as np
import scipy.io.wavfile as wavfile
import scipy.signal as sig

HZ = 48000
FALL, HIT, WRITE, SWOOSH, HEAVY, WRITTEN, EYES, DARK = 2.84, 3.22, 8.72, 9.52, 9.74, 10.8, 14.46, 15.36
FLICKERS, LEAVE = (11.62, 12.98), 13.85
rng = np.random.default_rng(256)
dry = np.zeros(int(DARK * HZ))
hall = np.zeros_like(dry)          # what the room answers to


def put(at, sound, loud=1.0, room=0.0):
    i = int(at * HZ)
    sound = sound[:max(0, len(dry) - i)]
    dry[i:i + len(sound)] += sound * loud
    hall[i:i + len(sound)] += sound * loud * room


def band(x, low, high, order=2):
    return sig.sosfilt(sig.butter(order, [low, min(high, HZ * .49)], 'band', fs=HZ, output='sos'), x)


def noise(time):
    return rng.standard_normal(int(time * HZ))


def fade(x, start=.001, end=.004):
    a, b = max(1, int(start * HZ)), max(1, int(end * HZ))
    x = x.copy()
    x[:a] *= np.linspace(0, 1, a)
    x[-b:] *= np.linspace(1, 0, b)
    return x


def bubble(pitch, damp, rise, time=None):
    """Air closed in by a liquid: a note that dies away and climbs while its bubble comes up."""
    time = time or min(.6, 7 / damp)
    t = np.arange(int(time * HZ)) / HZ
    return np.sin(2 * np.pi * pitch * (t + rise * damp * t * t / 2)) * np.exp(-damp * t) * np.minimum(1, t * 900)


def tick(low, high, time):
    x = band(noise(time * 6 + .004), low, high)
    return x / np.abs(x).max() * np.exp(-np.arange(len(x)) / HZ / time)


def drip(pitch, size):
    """One thick drop on something wet: the slap, the bubble under it and the smaller one that follows."""
    out = np.zeros(int(.7 * HZ))

    def add(at, x, loud):
        i = int(at * HZ)
        x = x[:len(out) - i]
        out[i:i + len(x)] += x * loud
    add(0, tick(500, 5200, .0035 + .004 * size), .5)
    add(.002, bubble(pitch * .42, 38, .05), .55 * size)
    add(.021, bubble(pitch, 30, .11), .8)
    add(.058, bubble(pitch * 1.55, 46, .16), .35)
    add(.094, bubble(pitch * 2.3, 70, .1), .13)
    return out


def splat(size, spread):
    """A heavy drop bursts: a slap and a blow, the mess that closes over it, and what is thrown about."""
    out = np.zeros(int(1.6 * HZ))

    def add(at, x, loud):
        i = int(at * HZ)
        x = x[:max(0, len(out) - i)]
        out[i:i + len(x)] += x * loud
    t = np.arange(int(.5 * HZ)) / HZ
    # The blow, felt more than heard.
    fall = 46 + 105 * np.exp(-t / .032)
    add(0, np.sin(2 * np.pi * np.cumsum(fall) / HZ) * np.exp(-t / .1) * np.minimum(1, t * 700), .8 * size)
    # The slap of something flat and wet, in three close layers.
    for at, low, high, time, loud in ((0, 900, 7500, .008, .75), (.004, 350, 2600, .024, .8), (.013, 180, 1100, .045, .55)):
        add(at, tick(low, high, time), loud)
    # The flesh of it: noise through a mouth that opens and closes.
    n = int(.42 * HZ)
    mess = noise(.42)
    wet = np.zeros(n)
    beat = sig.sosfiltfilt(sig.butter(2, 34, fs=HZ, output='sos'), rng.standard_normal(n))
    beat = np.clip(beat / beat.std() * .5 + .45, 0, 1.6)
    for low, high, loud in ((260, 620, 1), (700, 1300, .8), (1500, 2700, .42), (3000, 5200, .16)):
        part = band(mess, low, high)
        wet += part / part.std() * loud * np.roll(beat, int(rng.uniform(0, .02) * HZ))
    t = np.arange(n) / HZ
    add(.008, wet / np.abs(wet).max() * np.exp(-t / .085) * np.minimum(1, t * 160), .95)
    # It sucks itself together again.
    for _ in range(int(70 * spread)):
        at = .012 + .34 * spread * rng.random() ** 1.7
        pitch = 2 ** rng.uniform(np.log2(210), np.log2(1900))
        add(at, bubble(pitch, 34 + pitch * .05 * rng.uniform(.6, 1.5), rng.uniform(.05, .3)), .2 * rng.uniform(.25, 1) * (1 - at) * (420 / pitch) ** .28)
    # Specks that come down all around.
    for _ in range(int(34 * spread)):
        at = .1 + .85 * spread * rng.random() ** 1.35
        loud = .16 * rng.random() ** 1.8 * (1.12 - at)
        add(at, tick(1800, 9000, rng.uniform(.001, .003)), loud)
        add(at + .003, bubble(2 ** rng.uniform(np.log2(1100), np.log2(3600)), rng.uniform(75, 160), rng.uniform(.05, .2)), loud * 1.1)
    return out / np.abs(out).max()


def pull(time):
    """The drop lets go: a string of blood is drawn out and tears."""
    n = int(time * HZ)
    t = np.arange(n) / n
    grain = np.zeros(n)
    at = 0
    while at < n - 400:
        k = tick(700, 3800, .0011)[:n - at]
        grain[at:at + len(k)] += k * rng.uniform(.3, 1)
        at += int(HZ * (.004 + .02 * (1 - at / n) ** 1.6) * rng.uniform(.5, 1.6))
    return grain * t ** 2.4


def rush(time):
    """The air beside something that falls past the ear."""
    n = int(time * HZ)
    t = np.arange(n) / n
    out, x = np.zeros(n), noise(time)
    for low, high, middle in ((1500, 3400, .15), (800, 1900, .5), (380, 1000, .9)):
        part = band(x, low, high)
        out += part / part.std() * np.exp(-((t - middle) / .33) ** 2)
    return out / np.abs(out).max() * t ** 1.7


def spark(time, loud):
    """The bulb gives out: the wire arcs with the mains, and the glass answers."""
    n = int((time + .25) * HZ)
    out = np.zeros(n)
    at = 0.0
    while at < time:
        k = tick(1600, 9500, .0012)
        i = int(at * HZ)
        out[i:i + len(k)] += k * rng.uniform(.35, 1) * (1 - .5 * at / time)
        at += .01 + rng.uniform(-.0022, .0022)
    t = np.arange(n) / HZ
    for pitch, damp, level in ((3170, 34, .12), (5230, 48, .07), (7410, 70, .04)):
        out += np.sin(2 * np.pi * pitch * t) * np.exp(-damp * t) * level
    return out * loud


# ---- The pen ----
def recording(path):
    hz, x = wavfile.read(path)
    assert hz == HZ and x.ndim == 1
    return x / 32768.0


def clean(x, rest):
    """Takes out the hum and the hiss that lie under the recording, measured where nothing happens."""
    x = sig.sosfiltfilt(sig.butter(3, 170, 'high', fs=HZ, output='sos'), x)
    f, t, z = sig.stft(x, HZ, nperseg=1024, noverlap=768)
    level = np.abs(z)
    hiss = np.percentile(level, rest, axis=1, keepdims=True)
    keep = np.clip((level - 2.1 * hiss) / np.maximum(level, 1e-9), .04, 1)
    keep = sig.medfilt2d(keep, (5, 3))
    return sig.istft(z * keep, HZ, nperseg=1024, noverlap=768)[1][:len(x)]


pen, click = clean(recording(sys.argv[1]), 30), clean(recording(sys.argv[2]), 50)
# Paper more than desk: beside music only the scratch is left of a pen.
pen = sig.sosfiltfilt(sig.butter(1, 420, 'high', fs=HZ, output='sos'), pen) + .9 * band(pen, 2200, 9000)
touch = np.loadtxt(sys.argv[3])

# Its own strokes, from where the nib comes down.
step = HZ // 200
level = np.sqrt(np.convolve(pen ** 2, np.ones(step * 2) / (step * 2), 'same'))[::step]
floor = np.percentile(level, 55)
starts = [i for i in range(3, len(level) - 8) if level[i] > floor * 2.2 and level[i - 3:i].max() < level[i:i + 4].max() * .45]
used = {}


def stroke(time):
    """The part of the recording that scratches most evenly for so long, a new one each time."""
    n = max(4, int(time * 200))
    best, found = -1.0, 0
    for i in starts:
        if i + n >= len(level):
            continue
        part = level[i:i + n]
        worth = np.exp(np.log(part + 1e-5).mean()) * .5 ** used.get(i, 0) * rng.uniform(.8, 1.25)
        if worth > best:
            best, found = worth, i
    used[found] = used.get(found, 0) + 1
    a = max(0, found * step - int(.004 * HZ))
    return pen[a:a + int((time + .006) * HZ)].copy()


def drawn(rows):
    """One stroke of the line, with the pen's own scratch."""
    begin, end = rows[0, 0], rows[-1, 0]
    time, weight = end - begin, rows[0, 2]
    # A heavier hand sounds deeper.
    slow = 1.06 - .2 * weight
    x = stroke(time * slow)
    x = sig.resample(x, max(16, int(len(x) / slow)))
    n = len(x)
    # As even as the way of the hand, not as the hand that was recorded.
    smooth = np.sqrt(sig.sosfiltfilt(sig.butter(1, 22, fs=HZ, output='sos'), np.pad(x ** 2, 2400, 'reflect' if n > 2400 else 'edge'))[2400:2400 + n].clip(1e-10))
    x /= np.maximum(smooth, smooth.max() * .12)
    speed = np.interp(begin + np.arange(n) / HZ, rows[:, 0], np.minimum(1.3, rows[:, 1]))
    x *= (.14 + .86 * np.minimum(1, speed / .9) ** .8) * (.62 + .5 * weight)
    x = np.tanh(x * .33) * 2.4
    # The nib is set down.
    x[:int(.006 * HZ)] *= 1.5 + .7 * weight
    return begin, fade(x, .0012, min(.022, time * .3))


strokes = [touch[touch[:, 0] == n][:, 1:] for n in np.unique(touch[:, 0])]
for rows in strokes:
    begin, x = drawn(rows)
    long = SWOOSH - .01 < begin < HEAVY - .02
    put(begin, x, .12 if not long else .1, .07)
    if rows[0, 2] > .9:
        # The desk under the big letters.
        body = np.sin(2 * np.pi * np.cumsum(70 + 60 * np.exp(-np.arange(2400) / 500)) / HZ) * np.exp(-np.arange(2400) / 620)
        put(begin, fade(body), .06, .05)

# A pen is made ready in the dark before anything is written, and put away when all is said.
i = int(np.abs(click).argmax())
knock = click[max(0, i - int(.125 * HZ)):i + int(.16 * HZ)]
knock = fade(knock / np.abs(knock).max(), .004, .05)
put(WRITE - .46, knock, .6, .2)
put(WRITTEN + .27, knock, .5, .2)

# ---- The blood ----
put(FALL - .62, pull(.62), .11, .3)
put(FALL, bubble(330, 60, .5), .1, .25)
put(FALL + .02, rush(HIT - FALL - .02), .17, .2)
put(HIT, splat(1, 1), .86, .13)
put(WRITE - .004, splat(.45, .55), .34, .15)
put(12.35, drip(560, .8), .27, .32)
put(13.4, drip(690, .6), .22, .36)
for at in FLICKERS:
    put(at, spark(.07, 1), .12, .2)
put(LEAVE, spark(.17, 1), .16, .25)

# ---- The room: a large dark one that swallows what is high ----
t = np.arange(int(2.1 * HZ)) / HZ
answer = np.zeros(len(t))
for low, high, time in ((90, 350, .62), (350, 1100, .5), (1100, 3000, .34), (3000, 8000, .17)):
    part = band(rng.standard_normal(len(t)), low, high)
    answer += part / part.std() * np.exp(-t / time * 1.9)
answer *= np.minimum(1, np.maximum(0, t - .012) / .03)
for at, loud in ((.017, 7), (.029, -5.5), (.041, 4.5), (.063, -3.5)):
    answer[int(at * HZ)] += loud
answer /= np.sqrt((answer ** 2).sum())
out = dry + sig.fftconvolve(hall, answer)[:len(dry)] * 1.0

out = sig.sosfilt(sig.butter(2, 32, 'high', fs=HZ, output='sos'), out)
# A soft ceiling, and silence for the laugh.
out = np.where(np.abs(out) < .6, out, np.sign(out) * (.6 + .32 * np.tanh((np.abs(out) - .6) / .32)))
when = np.arange(len(out)) / HZ
out *= np.clip((EYES - .02 - when) / .35, 0, 1) ** 1.3
out[:int((FALL - .62) * HZ)] = 0
wavfile.write(sys.argv[4], HZ, np.round(out * 32767).astype(np.int16))
print(len(strokes), 'strokes', len(starts), 'cuts of the pen', len(out) / HZ, 's, peak', round(np.abs(out).max(), 2))
