"""Generates the tile rows for the Marina Club mission map (PT-1).

Legend: '#' wall, '.' indoor floor, 'D' door, 'L' locked door (tier 2), 'S' locked door (tier 1),
',' outdoor ground, 'T' palm (blocks), '=' jetty planks, '~' water, 'P' parked car (blocks).
Run: python3 tools/make_marina_map.py  -> prints JSON rows to paste/compare.
"""
import json, sys

W, H = 48, 30
g = [[',' for _ in range(W)] for _ in range(H)]

def rect_walls(x0, y0, x1, y1):
    for x in range(x0, x1 + 1):
        g[y0][x] = '#'; g[y1][x] = '#'
    for y in range(y0, y1 + 1):
        g[y][x0] = '#'; g[y][x1] = '#'

def fill(x0, y0, x1, y1, c):
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            g[y][x] = c

# Building shell and interior floor
fill(2, 2, 33, 22, '.')
rect_walls(2, 2, 33, 22)
# Upper wing walls: ballroom | bar | office, then corridor below
for x in range(2, 34): g[12][x] = '#'
for y in range(2, 13): g[y][17] = '#'
for y in range(2, 13): g[y][26] = '#'
# Lower wing: kitchen | staff room | storeroom
for x in range(2, 34): g[15][x] = '#'
for y in range(15, 23): g[y][17] = '#'
for y in range(15, 23): g[y][26] = '#'
# Doors
doors = {
    (2, 7): 'D',    # main entrance (west) into ballroom
    (17, 7): 'D',   # ballroom <-> bar
    (9, 12): 'D',   # ballroom -> corridor
    (21, 12): 'D',  # bar -> corridor
    (30, 12): 'L',  # office door (locked, tier 2)
    (8, 15): 'D',   # corridor -> kitchen
    (21, 15): 'D',  # corridor -> staff room
    (29, 15): 'D',  # corridor -> storeroom
    (33, 13): 'D',  # corridor -> terrace (east)
    (33, 19): 'S',  # storeroom -> service yard (service door, locked tier 1)
    (2, 18): 'D',   # kitchen -> west lawn
}
for (x, y), c in doors.items(): g[y][x] = c
# Water along the bottom, jetty into it
fill(0, 25, W - 1, H - 1, '~')
fill(37, 23, 39, H - 1, '=')
# Palms and parked cars
for (x, y) in [(1, 1), (46, 1), (36, 4), (44, 9), (1, 23), (12, 24), (24, 24), (45, 21), (35, 23)]:
    g[y][x] = 'T'
for (x, y) in [(6, 0), (7, 0), (10, 0), (11, 0)]:
    g[y][x] = 'P'

rows = [''.join(r) for r in g]

rooms = [  # name, kind, inner rectangle x0, y0, x1, y1
    ("Ballroom", "indoor", 3, 3, 16, 11),
    ("Bar", "indoor", 18, 3, 25, 11),
    ("Commodore's office", "indoor", 27, 3, 32, 11),
    ("Service corridor", "indoor", 3, 13, 32, 14),
    ("Kitchen", "indoor", 3, 16, 16, 21),
    ("Staff room", "indoor", 18, 16, 25, 21),
    ("Storeroom", "indoor", 27, 16, 32, 21),
    ("Terrace", "outdoor", 34, 2, 46, 12),
    ("Service yard", "outdoor", 34, 14, 46, 22),
    ("Jetty", "outdoor", 37, 23, 39, 29),
]
points = {
    "car_park": (8, 1), "front_lawn": (1, 9), "ballroom_center": (9, 7), "ballroom_stage": (5, 4),
    "ballroom_window": (14, 10), "bar_counter": (22, 6), "bar_back": (22, 4), "bar_corner": (19, 10),
    "office_desk": (30, 5), "office_safe": (31, 3), "office_door_inside": (30, 11), "office_door_outside": (30, 13),
    "corridor_west": (5, 13), "corridor_mid": (19, 14), "corridor_east": (31, 13),
    "kitchen": (10, 18), "staff_room": (22, 18), "storeroom": (30, 18),
    "terrace": (40, 6), "terrace_rail": (44, 11), "service_yard": (40, 19), "service_door_outside": (34, 19),
    "yard_gate": (44, 16), "jetty_start": (38, 23), "jetty_end": (38, 29),
}

def check():
    blocked = set("#TP~")
    for name, (x, y) in points.items():
        assert rows[y][x] not in blocked, (name, x, y, rows[y][x])

if __name__ == '__main__':
    check()
    out = {
        "id": "marina-club",
        "name": "San Corvo Yacht Club",
        "tileSize": 1000,
        "legend": {"#": "wall", ".": "floor", "D": "door", "L": "lockedDoor2", "S": "lockedDoor1",
                   ",": "ground", "T": "palm", "=": "jetty", "~": "water", "P": "car"},
        "rows": rows,
        "rooms": [{"name": n, "kind": k, "x0": a, "y0": b, "x1": c, "y1": d} for (n, k, a, b, c, d) in rooms],
        "points": {k: {"x": x, "y": y} for k, (x, y) in points.items()},
    }
    path = "src/Planner.Sim/Data/Maps/marina-club.json"
    import os; os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w") as f:
        json.dump(out, f, indent=1, ensure_ascii=False)
        f.write("\n")
    print("wrote", path)
