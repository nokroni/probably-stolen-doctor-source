"""Generate the Doctor mod's original bedside Foley and motor loops."""
from array import array
from math import cos, exp, pi, sin, tanh
from pathlib import Path
from random import Random
from wave import open as wav

RATE = 44_100
DEST = Path(__file__).resolve().parents[1] / "assets" / "audio"
rng = Random(338084)


def sine(hz, t):
    return sin(2 * pi * hz * t)


def write_pcm(name, samples):
    with wav(str(DEST / f"doctor-{name}.wav"), "wb") as writer:
        writer.setparams((1, 2, RATE, 0, "NONE", ""))
        writer.writeframes(array("h", samples).tobytes())


def write(name, seconds, level, signal, loop=False, soft_knee=None):
    frames = []
    smooth = 0.0
    for i in range(round(seconds * RATE)):
        time = i / RATE
        noise = rng.uniform(-1, 1)
        smooth = .82 * smooth + .18 * noise
        fade = 1 if loop else min(1, time / .004, (seconds - time) / .013)
        frames.append(signal(time, noise, smooth) * fade)
    scale = level / max(abs(sample) for sample in frames)
    samples = (round(sample * scale * 32767) for sample in frames)
    if soft_knee is not None:
        # Bring out the quieter fibers without raising the authored contact peak.
        shaped = [tanh(sample / (32768 * soft_knee)) for sample in samples]
        restore_peak = round(level * 32767) / max(abs(sample) for sample in shaped)
        samples = (round(sample * restore_peak) for sample in shaped)
    write_pcm(name, samples)


def hit(seconds, hz, noise_mix=.25, decay=.028, after=0):
    def sound(t, noise, smooth):
        age = t - after
        if age < 0 or age >= seconds:
            return 0
        return exp(-age / decay) * (sine(hz, age) + noise_mix * noise + .38 * smooth)
    return sound


def stroke(t, onset, duration):
    """Smooth contact envelope for a sliding surface or short flow of air."""
    age = (t - onset) / duration
    return sin(pi * age) ** 2 if 0 < age < 1 else 0


def discharge(t, noise, smooth):
    # A hard relay contact followed by a lower mechanical recoil from the housing.
    snap = exp(-t / .009) * (1.45 * noise + sine(1320, t))
    recoil = max(0, t - .014)
    thump = (1 - exp(-recoil / .003)) * exp(-recoil / .034)
    return snap + thump * (sine(145 - 240 * recoil, recoil) + .60 * smooth)


one_shots = (
    ("exam-cloth", .24, .046, lambda t, n, s: s * sin(pi * t / .24) * (1 + .38 * sine(13, t))),
    ("exam-page", .15, .051, hit(.14, 236, .75, .032)),
    ("adhesive", .11, .053, hit(.10, 337, .80, .029)),
    ("probe-clip", .09, .051, hit(.08, 811, .70, .012)),
    ("pad-tack", .16, .058, hit(.15, 195, .72, .029)),
    ("cuff-strap", .17, .056, hit(.16, 274, 2.8, .044)),
    ("cuff-valve", .21, .069, lambda t, n, s: exp(-t * 17) * (1.5 * s + .4 * n + .10 * sine(590, t))),
    ("relay", .09, .065, hit(.08, 429, .88, .013)),
    ("defib-snap", .20, .17, discharge),
    ("compression-pad", .11, .068, hit(.10, 83, .38, .026)),
)

for cue in one_shots:
    write(*cue)

# The old clasp consumed 150 ms of shared noise. Preserve the other cues' seeds
# while the shorter dressing fastener below uses its own noise.
for _ in range(round(.15 * RATE)):
    rng.random()
write("brace-latch", .12, .150, hit(.11, 465, .46, .031))
write("pack-seal", .14, .054, hit(.13, 276, 2.7, .032))

# Integral phase advances keep loop boundaries quiet at the native sample rate.
write("vent-loop", 3, .064, lambda t, n, s:
      (.31 * sine(56, t) + .35 * s) * (.20 + .8 * sin(pi * t / 3) ** 2) *
      sin(pi * t / 3) ** 2, loop=True)
write("compressor-loop", .55, .072, lambda t, n, s:
      (sine(72 / .55, t) + .6 * s) * sin(pi * t / .55) ** 12, loop=True)
write("charge-loop", 1, .046, lambda t, n, s:
      sine(181, t) + .24 * sine(363, t) + .08 * sine(39, t), loop=True)

write("mask-leak", .25, .041, lambda t, n, s:
      (s + .21 * n) * sin(pi * t / .25) ** 2 * (1 + .10 * sine(28, t)))
write("charge-release", .17, .041, lambda t, n, s:
      exp(-t * 22) * (.4 * sine(290 - 750 * t, t) + .37 * s + .12 * n))
write("infusion-click", .14, .048, hit(.13, 564, .84, .031))
cot_wheel = hit(.11, 148, .46, .025)
cot_brake = hit(.09, 422, .58, .018, .071)
write("cot-latch", .19, .054, lambda t, n, s:
      cot_wheel(t, n, s) + .47 * cot_brake(t, n, s))

write("sensor-release", .13, .046, hit(.11, 382, 1.4, .019))
write("cuff-abort", .19, .041, lambda t, n, s:
      exp(-t * 26) * (.15 * sine(178, t) + 1.1 * s + .14 * n))

# The printer motor feeds paper in short steps. A loose sheet flutters during
# travel, then taps the stiffer folder. Each sound starts at its animation phase.
write("paper-print", .53, .098, lambda t, n, s:
      stroke(t, 0, .53) ** .45 * (.55 + .45 * sine(32, t)) *
      (.56 * sine(172, t) + .24 * sine(344, t) + .12 * n + .52 * s))
write("paper-slide", .32, .080, lambda t, n, s:
      (.20 * n + s) * (stroke(t, 0, .21) + .55 * stroke(t, .14, .18)) *
      (.80 + .20 * sine(19, t)))
folder_edge = hit(.10, 306, .70, .020, .049)
write("paper-file", .19, .091, lambda t, n, s:
      .90 * stroke(t, 0, .082) * (s + .15 * n) + folder_edge(t, n, s))
write("exam-pass", .19, .073, lambda t, n, s:
      (stroke(t, 0, .12) + .64 * stroke(t, .084, .105)) *
      (s + .05 * n) * (.80 + .20 * sine(28, t)))

# Wound care and alignment use cloth, rubber, and tool contact. The segment
# click comes from the splint cradle and the retaining plate.
write("wrap-roll", .30, .104, lambda t, n, s:
      stroke(t, 0, .30) ** .68 * (.65 + .35 * sine(36 - 22 * t, t)) *
      (.95 * s + .22 * n + .10 * sine(106, t)))
cradle_seat = hit(.11, 184, .45, .024)
cradle_stop = hit(.06, 507, .29, .011, .029)
write("bone-seat", .14, .111, lambda t, n, s:
      cradle_seat(t, n, s) + .43 * cradle_stop(t, n, s))
write("pad-press", .16, .076, lambda t, n, s:
      stroke(t, 0, .16) * (1.3 * s + .18 * sine(87, t)))
tray_hit = hit(.15, 1295, .36, .031)
tray_rattle = hit(.11, 873, .32, .019, .068)
write("debris-tray", .19, .102, lambda t, n, s:
      tray_hit(t, n, s) + .47 * tray_rattle(t, n, s))
coupler_first = hit(.085, 418, .75, .016)
coupler_seated = hit(.080, 276, .50, .018, .055)
write("drain-coupler", .15, .090, lambda t, n, s:
      .70 * coupler_first(t, n, s) + coupler_seated(t, n, s))
write("drain-air", .40, .086, lambda t, n, s:
      stroke(t, 0, .40) ** .56 * exp(-3 * t) * (s + .34 * n))
write("drain-fluid", .37, .092, lambda t, n, s:
      (stroke(t, 0, .16) + .65 * stroke(t, .12, .15) + .40 * stroke(t, .24, .13)) *
      (.49 * s + sine(157 + 85 * sine(11, t), t)))
write("sampler-touch", .065, .084, hit(.065, 940, .55, .010))
sample_catch = hit(.12, 580, .32, .023, .055)
write("sampler-dock", .19, .087, lambda t, n, s:
      .65 * stroke(t, 0, .07) * (s + .18 * n) + sample_catch(t, n, s))
write("marker-stroke", .19, .070, lambda t, n, s:
      stroke(t, 0, .19) * (.35 * n + .64 * s + .07 * sine(1120 - 910 * t, t)))
tool_catch = hit(.09, 617, .40, .014)
tool_stop = hit(.08, 254, .42, .020, .041)
write("tool-seat", .15, .086, lambda t, n, s:
      tool_catch(t, n, s) + .71 * tool_stop(t, n, s))
write("bag-breath", .43, .086, lambda t, n, s:
      (stroke(t, 0, .29) + .43 * stroke(t, .23, .20)) *
      (s + .18 * n + .065 * sine(182, t)))
write("patient-breath", .53, .038, lambda t, n, s:
      (stroke(t, 0, .25) + .60 * stroke(t, .25, .28)) * (s + .045 * n))
write("core-drive", .36, .094, lambda t, n, s:
      stroke(t, 0, .36) ** .55 * (.73 * sine(110 + 80 * t, t) +
      .25 * sine(220 + 160 * t, t) + .29 * s) * (.86 + .14 * sine(39, t)))


def friction_loop(name, seconds, level, surface):
    """Overlap the end with the lead-in to keep texture and level continuous at the loop point."""
    count, overlap = round(seconds * RATE), round(.022 * RATE)
    smooth, body, samples = 0.0, 0.0, []
    for i in range(count + overlap):
        noise = rng.uniform(-1, 1)
        smooth += .27 * (noise - smooth)
        body += .052 * (smooth - body)
        samples.append(surface(i / RATE, noise - smooth, smooth - body, body))
    for i in range(overlap):
        mix = (1 - sine(.5, i / (overlap - 1) - .5)) / 2
        samples[count + i] = mix * samples[count + i] + (1 - mix) * samples[i]
    result = samples[overlap:]
    scale = level * 32767 / max(abs(v) for v in result)
    write_pcm(name, (round(v * scale) for v in result))


# The cloth has a broad rubbing body and irregular, brighter yarn brushing over the roll.
# The return stroke opens the weave, and the heavier cradle slides have a lower register.
def weave(t):
    return .74 + .16 * sine(17, t) + .08 * sine(37, t + .002 * sine(6, t))


friction_loop("cloth-wind", .79, .265, lambda t, h, m, b:
              weave(t) * (.15*h + 1.15*m + .82*b) + .16*m * sine(61, t))
friction_loop("cloth-unwind", .73, .245, lambda t, h, m, b:
              (.65 + .30 * sin(pi*22*t)**4) * (.23*h + .86*m + .84*b))
friction_loop("splint-slide", .81, .167, lambda t, h, m, b:
              (.69 + .25*sine(9,t)) * (2.7*b + .38*m + .033*sine(163+3*sine(7,t),t)))
friction_loop("instrument-slide", .67, .126, lambda t, h, m, b:
              (.66 + .22*sine(25,t)) * (1.5*b + .44*m + .04*h + .018*sine(717,t)))
friction_loop("marker-trace", .59, .105, lambda t, h, m, b:
              (.72 + .19*sine(27,t)) * (.22*h + m + .035*sine(1045+28*sine(6,t),t)))
write("cloth-grip", .12, .136, lambda t,n,s:
      stroke(t,0,.12)**.55 * (s + .12*n + .08*sine(120,t)), soft_knee=.085)


def band_noise(frequency, quality):
    omega = 2 * pi * frequency / RATE
    alpha = sin(omega) / (2 * quality)
    b = alpha / (1 + alpha)
    a1 = -2 * cos(omega) / (1 + alpha)
    a2 = (1 - alpha) / (1 + alpha)
    x1 = x2 = y1 = y2 = 0.0

    def filter_sample(value):
        nonlocal x1, x2, y1, y2
        sample = b * (value - x2) - a1 * y1 - a2 * y2
        x1, x2, y1, y2 = value, x1, sample, y1
        return sample

    return filter_sample


def write_dressing_fastener():
    """One cloth clasp catching, with a short low impact and a drier fabric edge."""
    count = round(.070 * RATE)
    noise = Random(419)
    fibers = [noise.uniform(-1, 1) for _ in range(count)]

    def texture(center, quality):
        apply_filter = band_noise(center, quality)
        samples = [apply_filter(value) for value in fibers]
        rms = (sum(sample * sample for sample in samples) / count) ** .5
        return [sample / rms for sample in samples]

    weave = texture(570, 1.7)
    catch = texture(1950, 3.6)
    edge = texture(2700, 3.2)
    samples = []
    for i in range(count):
        t = i / RATE
        phase = 390 * t + 55 * .035 * (1 - exp(-t / .035))
        impact = (sin(2 * pi * phase) + .23 * weave[i]) * exp(-t / .029)
        clasp = (.23 * catch[i] + .15 * edge[i]) * exp(-t / .016)
        contact = (1 - exp(-t / .0013)) * min(1, (count - 1 - i) / (.006 * RATE))
        samples.append(contact * (impact + clasp))
    scale = .40 * 32767 / max(abs(sample) for sample in samples)
    write_pcm("dressing-fastener", (round(scale * sample) for sample in samples))


write_dressing_fastener()


def write_layer_settle():
    """A soft palm contact and a brighter fabric tuck between the alarm and winding bands."""
    frames = round(.16 * RATE)
    noise = Random(5927)
    edge, weave, palm = band_noise(2200, 1.6), band_noise(2200 * .68, 1.8), band_noise(505, 1.5)

    def contact(age, decay, attack):
        return 0.0 if age <= 0 else (1.0 - exp(-age / attack)) * exp(-age / decay)

    samples = []
    for i in range(frames):
        # Retain the shared random stream's position for the other authored assets.
        rng.uniform(-1, 1)
        time = i / RATE
        cloth = tanh(5.4 * (edge(noise.uniform(-1, 1)) + .43 * weave(noise.uniform(-1, 1))))
        weight = tanh(6.5 * palm(noise.uniform(-1, 1)))
        press = contact(time, .047, .0027)
        tuck = contact(time - .047, .044, .004)
        release = min(1.0, (frames - 1 - i) / (.017 * RATE))
        sample = press * (.88 * weight + .095 * cloth) + tuck * (.75 * weight + .25 * cloth)
        samples.append(release * sample)
    scale = .51 * 32767 / max(abs(sample) for sample in samples)
    write_pcm("layer-settle", (round(scale * sample) for sample in samples))


write_layer_settle()
write("cloth-lift", .15, .113, lambda t,n,s:
      stroke(t,0,.15) * (s + .25*n) * (1 - .48*t/.15))
write("bone-grip", .10, .126, lambda t,n,s:
      stroke(t,0,.10) * (.61*s + .44*sine(112,t)*exp(-t*12)))
write("cradle-return", .16, .149, lambda t,n,s:
      stroke(t,0,.085)*(.55*s+sine(139-210*t,t)) + .37*stroke(t,.049,.102)*(s+sine(96,t)))
instrument_tap = hit(.07,591,.67,.015)
write("instrument-grip", .083, .110, lambda t,n,s: instrument_tap(t,n,s) + .38*stroke(t,.021,.058)*s)
instrument_bounce = hit(.1,403,.33,.021,.044)
instrument_rim = hit(.09,662,.43,.019)
write("instrument-return", .15, .121, lambda t,n,s: instrument_rim(t,n,s) + .52*instrument_bounce(t,n,s))
write("transducer-contact", .18, .125, lambda t,n,s:
      stroke(t,0,.09)*(.55*s+.27*sine(154,t)) + stroke(t,.052,.12)*(.69*s+.07*n))
carriage_stop = hit(.15,167,.42,.036)
carriage_catch = hit(.11,498,.54,.022,.067)
write("carriage-park", .20, .144, lambda t,n,s: carriage_stop(t,n,s) + .62*carriage_catch(t,n,s))

# A soft fingertip contact, rubber piston friction, then the hollow stop of the plastic barrel.
syringe_contact = hit(.055,216,.29,.014)
syringe_stop = hit(.078,343,.32,.018,.142)
write("syringe-plunger", .226, .139, lambda t,n,s:
      .55*syringe_contact(t,n,s) + stroke(t,.021,.137)*(.90*s+.07*n+.10*sine(157-260*t,t)) +
      .82*syringe_stop(t,n,s))

# Damp cotton brushes across the skin and back. The softer return ends before the pad lifts.
write("skin-swab", .47, .142, lambda t,n,s:
      stroke(t,.004,.228)*(.81*s+.11*n)*(1+.12*sine(21,t)) +
      .76*stroke(t,.244,.211)*(.89*s+.065*n)*(1+.09*sine(16,t)))


def ecmo_rotor(t, noise, smooth):
    # The rotor, blade harmonics and slow housing vibration complete whole cycles in two seconds.
    rotor = sine(104, t) + .44 * sine(208, t) + .16 * sine(416, t)
    bearings = .12 * sine(624, t) * (1 + .28 * sine(6.5, t))
    return rotor * (1 + .055 * sine(1.5, t)) + bearings


write("ecmo-loop", 2, .098, ecmo_rotor, loop=True)
