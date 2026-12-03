# -*- coding: utf-8 -*-
"""8294SQ 공개 순간 AWACS 끊김 대사(6-382): 목소리(24kHz wav) 끝을 뚝 자르고 무전 잡음(ACO_Radio_Static_Loop, 44.1kHz)을 덮어 이어 붙인다 — 순수 파이썬(numpy 없음).
실행: python Tools/aco_linklost_mix.py
  목소리 Assets/ACO_Addon/Audio/AWACSVoiceLines/8294SQ/8294SQ_LinkLost_Voice.wav(aco_elevenlabs — 8294sq_linklost)
  → 결과 8294SQ_LinkLost.wav(24kHz 모노). 잡음은 목소리 끝 0.12초 앞에서 0.05초에 걸쳐 커지고, 목소리는 끝 0.08초에 걸쳐 끊기며, 잡음은 1.6초 유지 뒤 0.6초에 걸쳐 사라진다."""
import array, os, wave

HERE = os.path.dirname(os.path.abspath(__file__))
DIR = os.path.normpath(os.path.join(HERE, '..', 'Assets', 'ACO_Addon', 'Audio'))
VOICE = os.path.join(DIR, 'AWACSVoiceLines', '8294SQ', '8294SQ_LinkLost_Voice.wav')
STATIC = os.path.join(DIR, 'Generated', 'ACO_Radio_Static_Loop.wav')
OUT = os.path.join(DIR, 'AWACSVoiceLines', '8294SQ', '8294SQ_LinkLost.wav')
RATE = 24000


def read(path):
    with wave.open(path, 'rb') as w:
        assert w.getsampwidth() == 2 and w.getnchannels() == 1
        sr = w.getframerate()
        a = array.array('h', w.readframes(w.getnframes()))
    return [x / 32768.0 for x in a], sr


def resample(x, sr, to):
    if sr == to:
        return x
    n = int(len(x) * to / sr)
    out = []
    for i in range(n):
        t = i * sr / to
        k = int(t)
        f = t - k
        b = x[k + 1] if k + 1 < len(x) else x[k]
        out.append(x[k] * (1 - f) + b * f)
    return out


voice, vsr = read(VOICE)
voice = resample(voice, vsr, RATE)
static, ssr = read(STATIC)
static = resample(static, ssr, RATE)
vpeak = max(abs(v) for v in voice) or 1.0
speak = max(abs(s) for s in static) or 1.0
gain = 0.55 * vpeak / speak

cut = int(0.08 * RATE)
for i in range(cut):
    voice[len(voice) - cut + i] *= 1.0 - i / cut

start = max(len(voice) - int(0.12 * RATE), 0)
rise, hold, fall = int(0.05 * RATE), int(1.6 * RATE), int(0.6 * RATE)
total = start + rise + hold + fall
out = voice + [0.0] * (total - len(voice))
for i in range(rise + hold + fall):
    if i < rise:
        env = i / rise
    elif i < rise + hold:
        env = 1.0
    else:
        env = 1.0 - (i - rise - hold) / fall
    out[start + i] += static[i % len(static)] * gain * env

peak = max(abs(v) for v in out)
if peak > 0.98:
    out = [v * 0.98 / peak for v in out]
with wave.open(OUT, 'wb') as w:
    w.setnchannels(1)
    w.setsampwidth(2)
    w.setframerate(RATE)
    w.writeframes(array.array('h', [int(max(-1.0, min(1.0, v)) * 32767) for v in out]).tobytes())
print('made', OUT, '%.2fs' % (len(out) / RATE))
