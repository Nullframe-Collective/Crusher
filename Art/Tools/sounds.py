import os, sys, wave
import numpy as np

out = sys.argv[1]
os.makedirs(out, exist_ok=True)
SR = 44100
rng = np.random.default_rng(5)


def t(sec):
    return np.arange(int(SR * sec)) / SR


def env(n, a, d, sustain=1.0, release=None):
    e = np.ones(n) * sustain
    ai = max(1, int(a * SR))
    e[:ai] = np.linspace(0, 1, ai)
    if release is not None:
        ri = max(1, int(release * SR))
        e[-ri:] *= np.linspace(1, 0, ri) ** 2
    if d:
        di = int(d * SR)
        e[ai:ai + di] = np.linspace(1, sustain, min(di, n - ai))[: max(0, min(di, n - ai))]
    return e


def lowpass(x, a):
    y = np.zeros_like(x)
    acc = 0.0
    for i in range(len(x)):
        acc += a * (x[i] - acc)
        y[i] = acc
    return y


def lp(x, cutoff):
    a = 1 - np.exp(-2 * np.pi * cutoff / SR)
    from itertools import accumulate
    return np.array(list(accumulate(x, lambda p, v: p + a * (v - p))))


def hp(x, cutoff):
    return x - lp(x, cutoff)


def noise(sec):
    return rng.uniform(-1, 1, int(SR * sec))


def norm(x, peak=0.89):
    m = np.max(np.abs(x))
    return x / m * peak if m > 0 else x


def loopify(x, fade=0.15):
    f = int(fade * SR)
    head, tail = x[:f], x[-f:]
    w = np.linspace(0, 1, f)
    mixed = tail * (1 - w) + head * w
    return np.concatenate([mixed, x[f:-f]])


def write(name, x, stereo=False):
    x = np.clip(x, -1, 1)
    data = (x * 32767).astype(np.int16)
    with wave.open(os.path.join(out, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())
    print(name, round(len(x) / SR, 2))


def crackle(sec, rate, width=0.004):
    x = np.zeros(int(SR * sec))
    count = int(sec * rate)
    for _ in range(count):
        p = rng.integers(0, len(x) - int(SR * 0.03))
        ln = int(SR * rng.uniform(0.002, width * 3))
        burst = rng.uniform(-1, 1, ln) * np.exp(-np.linspace(0, 6, ln)) * rng.uniform(0.3, 1)
        x[p:p + ln] += burst
    return x


T = t(3.0)
hum = 0.35 * np.sin(2 * np.pi * 60 * T) + 0.22 * np.sin(2 * np.pi * 120 * T) + 0.12 * np.sin(2 * np.pi * 180 * T + 0.5)
hum *= 0.85 + 0.15 * np.sin(2 * np.pi * 0.66667 * T)
buzz = hp(crackle(3.0, 55), 1800) * 0.9
write("crit_loop", norm(loopify(hum + buzz), 0.7))

T = t(0.45)
zap = hp(noise(0.45), 1500) * np.exp(-T * 9) + 0.5 * np.sin(2 * np.pi * (900 - 700 * T) * T) * np.exp(-T * 7)
write("crit_on", norm(zap + 0.6 * crackle(0.45, 90) * np.exp(-T * 5)))

T = t(0.5)
hit = np.sin(2 * np.pi * (1300 + 600 * T) * T) * np.exp(-T * 10) + 0.6 * np.sin(2 * np.pi * 2600 * T) * np.exp(-T * 14)
hit += 0.5 * hp(noise(0.5), 3000) * np.exp(-T * 20)
write("crit_hit", norm(hit))

T = t(2.2)
chord = sum(np.sin(2 * np.pi * f * T) * a for f, a in ((55, 0.6), (82.4, 0.4), (110, 0.35), (164.8, 0.2)))
shimmer = hp(noise(2.2), 5000) * (0.2 + 0.2 * np.sin(2 * np.pi * 7 * T))
bell = sum(np.sin(2 * np.pi * f * T) * np.exp(-T * 2.2) * a for f, a in ((880, 0.25), (1318, 0.18), (1760, 0.12)))
write("wrath_ready", norm((chord + shimmer + bell) * env(len(T), 0.25, 0, 1, 0.9)))

T = t(1.6)
boom = np.sin(2 * np.pi * (70 - 30 * T) * T) * np.exp(-T * 3) * 1.2
shatter = hp(noise(1.6), 2500) * np.exp(-T * 4) + crackle(1.6, 160, 0.008) * np.exp(-T * 3) * 0.8
ring = sum(np.sin(2 * np.pi * f * T) * np.exp(-T * 3.5) for f in (1567, 2349, 3136)) * 0.15
write("wrath_hit", norm(boom + shatter + ring))

T = t(1.2)
whine = np.sin(2 * np.pi * np.cumsum(300 + 500 * (T / 1.2)) / SR) * 0.4 + lp(noise(1.2), 900) * 0.6
write("charge_prep", norm(loopify(whine * (0.7 + 0.3 * np.sin(2 * np.pi * 9 * T)))))

T = t(0.9)
whoosh = lp(noise(0.9), 1500) * np.exp(-((T - 0.25) / 0.25) ** 2) + hp(noise(0.9), 4000) * 0.3 * np.exp(-T * 5)
write("charge_dash", norm(whoosh))

T = t(0.9)
thud = np.sin(2 * np.pi * (90 - 40 * T) * T) * np.exp(-T * 7) + 0.5 * lp(noise(0.9), 700) * np.exp(-T * 9) + 0.4 * hp(noise(0.9), 3000) * np.exp(-T * 18)
write("charge_hit", norm(thud))

T = t(2.0)
shock = np.sin(2 * np.pi * (55 - 20 * T) * T) * np.exp(-T * 2.2) * 1.3 + lp(noise(2.0), 400) * np.exp(-T * 2.5)
ice = hp(noise(2.0), 3000) * np.exp(-T * 3.5) * 0.6 + crackle(2.0, 220, 0.01) * np.exp(-T * 2) * 0.7
write("shatter", norm(shock + ice))

T = t(0.7)
down = lp(noise(0.7), 2200) * (T / 0.7) ** 1.5 + 0.3 * np.sin(2 * np.pi * np.cumsum(900 - 700 * T / 0.7) / SR) * (T / 0.7)
write("slam", norm(down * env(len(T), 0.02, 0, 1, 0.08)))

T = t(0.8)
up = lp(noise(0.8), 1800) * np.exp(-((T - 0.2) / 0.2) ** 2) + 0.35 * np.sin(2 * np.pi * np.cumsum(200 + 600 * T / 0.8) / SR) * np.exp(-T * 4)
write("superjump", norm(up))

T = t(0.7)
stomp = np.sin(2 * np.pi * (70 - 30 * T) * T) * np.exp(-T * 6) * 1.2 + 0.5 * lp(noise(0.7), 500) * np.exp(-T * 8) + 0.3 * crackle(0.7, 60) * np.exp(-T * 6)
write("stomp", norm(stomp))

T = t(3.0)
horn = sum(np.sin(2 * np.pi * f * T + np.sin(2 * np.pi * 5 * T) * 0.2) * a for f, a in ((73.4, 0.6), (110, 0.4), (146.8, 0.3), (220, 0.12)))
write("crusher_spawn", norm(horn * env(len(T), 0.4, 0, 1, 1.2) + 0.4 * lp(noise(3.0), 200) * np.exp(-T)))

T = t(2.5)
win = sum(np.sin(2 * np.pi * f * T) * np.exp(-np.maximum(T - d, 0) * 1.5) * (T >= d) * 0.3 for f, d in ((523, 0), (659, 0.25), (784, 0.5), (1046, 0.75)))
write("players_win", norm(win))

T = t(2.5)
lose = sum(np.sin(2 * np.pi * f * T) * np.exp(-np.maximum(T - d, 0) * 1.2) * (T >= d) * 0.3 for f, d in ((220, 0), (207.6, 0.3), (196, 0.6), (146.8, 0.9)))
write("crusher_win", norm(lose + 0.3 * lp(noise(2.5), 150) * np.exp(-T)))

T = t(4.0)
idle = 0.25 * np.sin(2 * np.pi * 41.2 * T) + 0.15 * np.sin(2 * np.pi * 82.4 * T + np.sin(2 * np.pi * 0.25 * T)) + 0.12 * hp(lp(noise(4.0), 3000), 1500) * (0.6 + 0.4 * np.sin(2 * np.pi * 0.5 * T))
write("sword_hum", norm(loopify(idle, 0.3), 0.6))

T = t(0.35)
swing = lp(noise(0.35), 3000) * np.exp(-((T - 0.12) / 0.07) ** 2) + 0.3 * np.sin(2 * np.pi * (1200 - 900 * T) * T) * np.exp(-T * 10)
write("ready_tick", norm(swing))
