# Select: a house, trees and a road inside a rectangle that is pulled with the mouse, and a copy of the house that follows it.
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from kit import *

gold, white = shine('gold', '#ffa200', 1.5, 3.0), shine('ink', '#ffffff', 1.1)
blue, violet, pink = shine('cyan', CYAN[0], 1.7, 5.0), shine('violet', '#8a3cff', 1.9, 5.0), shine('pink', PINK[0], 1.9, 6.0)
dark, picked = material('dark', '#0b0c14', 0.6), material('picked', '#4a2c00', 0.6, glow=0.4)
lamps = [shine('window ' + c, c, 1.0) for c in ('#ffd48a', '#fff1d0', '#9fe0ff')]

lit('First', 'SELECT', 8.6, *PINK, (0, -0.35, 6.55), thick=0.06, spacing=1.1)
lit('First in water', 'SELECT', 8.6, *PINK, (0, -0.9, 1.7), 0.0, 0.6, False)
LOW = 0.45


def house(a, b, top, edge, fill, lamps_on=True, y=-0.2):
    line = [(a, LOW)] + top + [(b, LOW)]
    plate('House', [line], (0, y, 0), fill)
    tube('Edge', [(x, y - 0.06, z) for x, z in line], 0.048, edge)
    high, n = min(z for _, z in top), max(2, round((b - a - 0.2) / 0.36))
    for i in range(n):
        for j in range(int((high - LOW - 0.25) / 0.46)):
            x, z = a + (b - a) * (i + 0.5) / n, LOW + 0.36 + j * 0.46
            if lamps_on and random.random() < 0.75: plate('Window', [rect(x - 0.085, z - 0.12, x + 0.085, z + 0.12)], (0, y - 0.03, 0), random.choice(lamps))


def tree(u, k, edge, fill):
    tube('Trunk', [(u, -0.26, LOW), (u, -0.26, LOW + 0.4 * k)], 0.045, edge)
    line = [(u - 0.42 * k, LOW + 0.38 * k), (u + 0.42 * k, LOW + 0.38 * k), (u, LOW + 1.5 * k)]
    plate('Tree', [line], (0, -0.24, 0), fill)
    tube('Edge', [(a, -0.28, b) for a, b in line], 0.04, edge, True)


house(-5.1, -3.95, [(-5.1, 2.2), (-3.95, 2.2)], blue, dark)
house(3.55, 4.95, [(3.55, 2.7), (4.25, 3.35), (4.95, 2.7)], violet, dark)
# What is selected
house(-2.55, -1.05, [(-2.55, 2.75), (-1.8, 3.4), (-1.05, 2.75)], gold, picked)
tree(-0.35, 1.05, gold, picked)
house(0.35, 1.75, [(0.35, 2.15), (1.75, 2.15)], gold, picked)
tube('Ground', [(-5.4, -0.3, LOW), (5.4, -0.3, LOW)], 0.05, blue)


def dashes(a, b, long_=0.3, gap=0.2):
    d = math.dist(a, b)
    n = max(1, round((d + gap) / (long_ + gap)))
    step = (d + gap) / n
    for i in range(n):
        s, e = i * step / d, (i * step + step - gap) / d
        tube('Frame', [(a[0] + (b[0] - a[0]) * q, -0.7, a[1] + (b[1] - a[1]) * q) for q in (s, e)], 0.05, white)


L, R, B, T = -3.1, 2.35, 0.85, 4.3
for a, b in (((L, T), (R, T)), ((R, T), (R, B)), ((R, B), (L, B)), ((L, B), (L, T))): dashes(a, b)
for u in (L, R):
    for v in (B, T): box('Corner', (0.26, 0.05, 0.26), (u, -0.74, v), white, low=-0.13)

# The four ways it can be moved
cu, cz, r = 1.05, 3.3, 0.62
for a in range(0, 360, 90):
    c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
    tube('Way', [(cu, -0.72, cz), (cu + c * r, -0.72, cz + s * r)], 0.055, pink)
    tube('Way', [(cu + c * (r - 0.2) - s * 0.2, -0.72, cz + s * (r - 0.2) + c * 0.2), (cu + c * r, -0.72, cz + s * r), (cu + c * (r - 0.2) + s * 0.2, -0.72, cz + s * (r - 0.2) - c * 0.2)], 0.055, pink)
mouse((R, -0.8, B + 0.05))

# The street would hide the lower end of the mouse. Closer to the camera, and smaller by as much, it looks the same and stands free of it.
eye = Vector((0.0, -16.5, 2.5))
bpy.context.view_layer.update()
for o in bpy.data.objects:
    if o.name.startswith("Mouse"): o.matrix_world = Matrix.Translation(eye) @ Matrix.Scale(0.62, 4) @ Matrix.Translation(-eye) @ o.matrix_world

draw(('Frame', 'Corner', 'Way', 'Mouse'))
