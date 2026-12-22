"""Generate a linear Radiance RGBE sky using a spherical atmosphere.

The default sun is opposite the serialized directional light in Test_A/B/C.
This is an approximation of the built-in sky, with independently integrated
Rayleigh and Mie scattering. No Unity installation or Python packages are needed.
"""
import argparse
import math
from pathlib import Path

EARTH = 6360.0                 # km
ATMOSPHERE = 6420.0            # km
CAMERA = EARTH + 0.002         # km
RAYLEIGH_HEIGHT = 8.0          # km
MIE_HEIGHT = 1.2               # km
RAYLEIGH = (0.0058, 0.0135, 0.0331)  # inverse km
MIE = 0.0044                   # inverse km
G = 0.8
GROUND = (0.112, 0.100, 0.095)  # linear diffuse albedo
SUN = (0.334565329057737, 0.743145001822782, -0.579483974404939)
SUN_COLOR = (0.82, 0.91, 1.0)


def normalized(v):
    length = math.sqrt(sum(x*x for x in v))
    if not math.isfinite(length) or length <= 0:
        raise ValueError("sun direction must be finite and nonzero")
    return tuple(x / length for x in v)


def sphere_exit(radius, projection, boundary):
    return -projection + math.sqrt(max(0.0, projection*projection + boundary*boundary - radius*radius))


def densities(radius):
    height = max(0.0, radius - EARTH)
    return math.exp(-height / RAYLEIGH_HEIGHT), math.exp(-height / MIE_HEIGHT)


def sun_depth(radius, projection):
    # A ray toward the sun is occluded when it intersects the planet.
    disc = projection*projection + EARTH*EARTH - radius*radius
    if projection < 0 and disc >= 0:
        return None
    distance = sphere_exit(radius, projection, ATMOSPHERE)
    step = distance / 6
    r_depth = m_depth = 0.0
    for i in range(6):
        t = (i + 0.5) * step
        r = math.sqrt(max(0.0, radius*radius + t*t + 2*t*projection))
        dr, dm = densities(r)
        r_depth += dr * step
        m_depth += dm * step
    return r_depth, m_depth


def radiance(mu, sun_cos, sun_y, sun_color):
    # mu is the view ray's vertical component, sun_cos its dot with the sun.
    distance = sphere_exit(CAMERA, CAMERA*mu, ATMOSPHERE)
    ground_hit = False
    disc = (CAMERA*mu)**2 + EARTH*EARTH - CAMERA*CAMERA
    if mu < 0 and disc >= 0:
        ground_distance = -CAMERA*mu - math.sqrt(disc)
        if 0 < ground_distance < distance:
            distance, ground_hit = ground_distance, True
    step = distance / 12
    optical_r = optical_m = 0.0
    sum_r = [0.0]*3
    sum_m = [0.0]*3
    for i in range(12):
        t = (i + 0.5)*step
        radius = math.sqrt(max(0.0, CAMERA*CAMERA + t*t + 2*CAMERA*t*mu))
        dr, dm = densities(radius)
        vr, vm = optical_r + dr*step*0.5, optical_m + dm*step*0.5
        light_projection = CAMERA*sun_y + t*sun_cos
        depths = sun_depth(radius, light_projection)
        if depths is not None:
            sr, sm = depths
            for c in range(3):
                tr = math.exp(-RAYLEIGH[c]*(vr+sr) - MIE*(vm+sm))
                sum_r[c] += tr*dr*step
                sum_m[c] += tr*dm*step
        optical_r += dr*step
        optical_m += dm*step
    phase_r = 3*(1+sun_cos*sun_cos)/(16*math.pi)
    phase_m = (1-G*G)/(4*math.pi*(1+G*G-2*G*sun_cos)**1.5)
    result = [18*sun_color[c]*(RAYLEIGH[c]*sum_r[c]*phase_r + MIE*sum_m[c]*phase_m) for c in range(3)]
    if ground_hit:
        sun_projection = CAMERA*sun_y + distance*sun_cos
        direct = sun_depth(EARTH + 0.0001, sun_projection)
        if direct is not None:
            sr, sm = direct
            sun_height = max(0.0, sun_projection/EARTH)
            for c in range(3):
                transmission = math.exp(-RAYLEIGH[c]*(optical_r+sr) - MIE*(optical_m+sm))
                result[c] += GROUND[c]*18*sun_color[c]*sun_height*transmission/math.pi
    else:
        # A finite solar disk, softened over approximately half a texel.
        angle = math.acos(max(-1.0, min(1.0, sun_cos)))
        disk = max(0.0, min(1.0, (0.019-angle)/0.006))
        if disk > 0:
            disk = disk*disk*(3-2*disk)
            direct = sun_depth(CAMERA, CAMERA*sun_y)
            if direct is not None:
                sr, sm = direct
                for c in range(3):
                    result[c] += 25*sun_color[c]*disk*math.exp(-RAYLEIGH[c]*sr-MIE*sm)
    # Blend the ground over a narrow band to avoid a hard line at the horizon.
    if -0.025 < mu < 0:
        horizon = radiance(0.0, sun_cos, sun_y, sun_color)
        blend = -mu / 0.025
        result = [horizon[c]*(1-blend) + result[c]*blend for c in range(3)]
    return tuple(max(0.0, min(25.0, x)) for x in result)


def rgbe(rgb):
    peak = max(rgb)
    if peak < 1e-32:
        return (0, 0, 0, 0)
    mantissa, exponent = math.frexp(peak)
    scale = mantissa*256/peak
    return (*[min(255, int(x*scale)) for x in rgb], exponent+128)


def encode_channel(values):
    out = bytearray()
    i = 0
    while i < len(values):
        run = 1
        while i+run < len(values) and run < 127 and values[i+run] == values[i]:
            run += 1
        if run >= 4:
            out.extend((128+run, values[i]))
            i += run
            continue
        start = i
        i += run
        while i < len(values) and i-start < 128:
            run = 1
            while i+run < len(values) and run < 4 and values[i+run] == values[i]:
                run += 1
            if run >= 4:
                break
            i += min(run, 128-(i-start))
        out.append(i-start)
        out.extend(values[start:i])
    return out


def generate(width, height, sun, color):
    if not (8 <= width <= 32767 and 1 <= height <= 16384):
        raise ValueError("unsupported RGBE dimensions")
    sun = normalized(sun)
    if not all(math.isfinite(x) and x >= 0 for x in color):
        raise ValueError("sun color must be finite and nonnegative")
    data = bytearray(f"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y {height} +X {width}\n".encode("ascii"))
    longitude = [((x+0.5)/width-0.5)*2*math.pi for x in range(width)]
    horizontal_dot = [math.sin(a)*sun[0] + math.cos(a)*sun[2] for a in longitude]
    for y in range(height):
        theta = (y+0.5)*math.pi/height
        mu, horizontal = math.cos(theta), math.sin(theta)
        pixels = [rgbe(radiance(mu, horizontal*horizontal_dot[x]+mu*sun[1], sun[1], color))
                  for x in range(width)]
        data.extend((2, 2, width >> 8, width & 255))
        for c in range(4):
            data.extend(encode_channel([p[c] for p in pixels]))
    return bytes(data)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--width", type=int, default=1024)
    parser.add_argument("--height", type=int, default=512)
    parser.add_argument("--sun", type=float, nargs=3, default=SUN, metavar=("X", "Y", "Z"))
    parser.add_argument("--color", type=float, nargs=3, default=SUN_COLOR, metavar=("R", "G", "B"))
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    result = generate(args.width, args.height, args.sun, args.color)
    if args.check:
        if not args.output.is_file() or args.output.read_bytes() != result:
            raise SystemExit("Sky resource differs from generated output")
        print("Sky resource matches.")
    else:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_bytes(result)
        print(f"Wrote {args.output} ({len(result)} bytes).")


if __name__ == "__main__":
    main()
