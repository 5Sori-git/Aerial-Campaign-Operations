# -*- coding: utf-8 -*-
"""통신 불량 대사 믹스(6-407 스칼렛1 — 화이트아웃 직후 AWACS 재부팅): 목소리 밑에 무전 잡음을 깔고, 말소리가 있는 곳 몇 군데를 뚝 끊어
잡음 덩어리로 바꾸며, 끝은 잡음 속으로 흐려진다 — 순수 파이썬(numpy 없음).
실행: python Tools/aco_breakup_mix.py [입력 wav] [출력 wav]
  기본 입력 Assets/ACO_Addon/Audio/AWACSVoiceLines/Scarlet/Scarlet_Reboot_Voice.wav(aco_elevenlabs — scarlet_reboot)
  → 기본 출력 Scarlet_Reboot.wav(24kHz 모노). 잡음은 Audio/Generated/ACO_Radio_Static_Loop.wav(44.1kHz — 24kHz로 바꿔 돌려 쓴다).
끊는 자리: 목소리 길이의 CUTS 비율 근처에서 말소리가 가장 큰 20ms 칸(쉼표 · 숨 사이에 끊으면 티가 안 나서). 같은 입력이면 늘 같은 결과."""
import array, math, os, sys, wave

HERE = os.path.dirname(os.path.abspath(__file__))
DIR = os.path.normpath(os.path.join(HERE, '..', 'Assets', 'ACO_Addon', 'Audio'))
VOICE = os.path.join(DIR, 'AWACSVoiceLines', 'Scarlet', 'Scarlet_Reboot_Voice.wav')
STATIC = os.path.join(DIR, 'Generated', 'ACO_Radio_Static_Loop.wav')
OUT = os.path.join(DIR, 'AWACSVoiceLines', 'Scarlet', 'Scarlet_Reboot.wav')
RATE = 24000

# (목소리 길이 비율, 끊는 길이 초) — 자막의 "Every— · data— · Reboot—" 쯤
CUTS = [(0.30, 0.32), (0.50, 0.38), (0.68, 0.26)]
BED = 0.10          # 깔리는 잡음 크기
BURST = 0.55        # 끊긴 자리 잡음 크기
FLUTTER = 0.18      # 말소리 크기 떨림(무전 불안정) 깊이
TAIL_FADE = 0.45    # 끝에서 목소리가 잡음에 묻히는 시간(초)
TAIL_HOLD = 0.5     # 목소리가 끝난 뒤 잡음 유지(초)
TAIL_OUT = 0.5      # 그 뒤 잡음이 사라지는 시간(초)


def read(path):
    with wave.open(path, 'rb') as w:
        assert w.getsampwidth() == 2, path
        ch = w.getnchannels()
        sr = w.getframerate()
        a = array.array('h', w.readframes(w.getnframes()))
    if ch == 2:
        a = array.array('h', [(a[i] + a[i + 1]) // 2 for i in range(0, len(a), 2)])
    return [x / 32768.0 for x in a], sr


def resample(x, sr, to):
    if sr == to:
        return x
    n = int(len(x) * to / sr)
    out = []
    for i in range(n):
        t = i * sr / to
        j = int(t)
        f = t - j
        a = x[j] if j < len(x) else 0.0
        b = x[j + 1] if j + 1 < len(x) else a
        out.append(a + (b - a) * f)
    return out


def ramp(i, start, length):
    if length <= 0:
        return 1.0
    return min(max((i - start) / length, 0.0), 1.0)


def main():
    src = sys.argv[1] if len(sys.argv) > 1 else VOICE
    dst = sys.argv[2] if len(sys.argv) > 2 else OUT
    v, sr = read(src)
    v = resample(v, sr, RATE)
    s, ssr = read(STATIC)
    s = resample(s, ssr, RATE)
    peak = max(1e-6, max(abs(x) for x in s))
    s = [x / peak for x in s]
    n = len(v)

    # 20ms 칸 크기(말소리 찾기)
    win = int(RATE * 0.02)
    rms = []
    for k in range(0, n, win):
        seg = v[k:k + win]
        rms.append((sum(x * x for x in seg) / max(len(seg), 1)) ** 0.5)
    cuts = []
    for frac, length in CUTS:
        c = int(frac * len(rms))
        lo, hi = max(c - 12, 0), min(c + 12, len(rms))
        best = max(range(lo, hi), key=lambda k: rms[k])
        start = best * win
        cuts.append((start, start + int(length * RATE)))

    fade_s = int(TAIL_FADE * RATE)
    hold = int(TAIL_HOLD * RATE)
    out_n = int(TAIL_OUT * RATE)
    total = n + hold + out_n
    edge = int(0.006 * RATE)   # 끊김 가장자리(딸깍 소리 방지)
    res = []
    for i in range(total):
        st = s[i % len(s)]
        voice = v[i] if i < n else 0.0
        # 무전 떨림(느린 두 사인 — 늘 같은 결과)

        wob = 1.0 - FLUTTER * (0.5 + 0.5 * math.sin(i * 2 * math.pi * 5.3 / RATE) * math.sin(i * 2 * math.pi * 1.7 / RATE))
        vg = wob
        sg = BED
        for a, b in cuts:
            if a - edge <= i < b + edge:
                inside = min(ramp(i, a - edge, edge), 1.0 - ramp(i, b, edge))
                vg *= 1.0 - inside
                sg = max(sg, BED + (BURST - BED) * inside)
        if i >= n - fade_s:
            t = ramp(i, n - fade_s, fade_s)
            vg *= 1.0 - t
            sg = max(sg, BED + (BURST * 0.8 - BED) * t)
        if i >= n + hold:
            sg *= 1.0 - ramp(i, n + hold, out_n)
        res.append(voice * vg + st * sg)
    m = max(1e-6, max(abs(x) for x in res))
    g = min(1.0, 0.95 / m)
    pcm = array.array('h', [int(max(-1.0, min(1.0, x * g)) * 32767) for x in res])
    with wave.open(dst, 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(pcm.tobytes())
    print('cuts(s):', ', '.join('%.2f-%.2f' % (a / RATE, b / RATE) for a, b in cuts), '| length %.2fs ->' % (total / RATE), dst)


if __name__ == '__main__':
    main()
