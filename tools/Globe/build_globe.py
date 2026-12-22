#!/usr/bin/env python3
"""
Builds the map of the globe (src/BibleStudy.App/Assets/Globe) from public domain data:
  * coasts, lakes and rivers: Natural Earth (public domain), 1:50m for the world and 1:10m for the lands of the Bible;
  * relief: the "terrarium" elevation tiles (AWS open data, bucket elevation-tiles-prod), only zoom 3 and 6. At these zooms they are made of
    ETOPO1 (NOAA) and GMTED2010 (USGS/NGA) alone, both public domain; the header X-Imagery-Sources of every tile is checked for that.

    python3 tools/Globe/build_globe.py [cache folder]

Needs numpy and Pillow. Writes for the world (equirectangular, whole earth) and the region (LON0..LON1, LAT0..LAT1):
  *-shade.jpg   hillshade (grey 128 = flat)
  *-height.jpg  height: 128 = sea level, above it the square root of the height, below it that of the depth
  *-land.png    land = white, sea and lakes = black
and lines.bin.gz (coasts and rivers, see write_lines).
"""
import gzip, io, json, math, os, struct, sys, urllib.request
from concurrent.futures import ThreadPoolExecutor
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "src", "BibleStudy.App", "Assets", "Globe")
CACHE = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cache")
NE = "https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson/"
TILES = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/"
LON0, LON1, LAT0, LAT1 = 8.0, 52.0, 20.0, 46.0


def fetch(url, name):
    path = os.path.join(CACHE, name)
    if not os.path.exists(path):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with urllib.request.urlopen(url, timeout=120) as r:
            data = r.read()
            sources = r.headers.get("X-Imagery-Sources") or r.headers.get("x-amz-meta-x-imagery-sources") or ""
        for s in filter(None, (x.strip().split("/")[0] for x in sources.split(","))):
            if s not in ("etopo1", "gmted"):
                raise SystemExit(f"{url}: source {s} is not one of the public domain ones")
        with open(path, "wb") as f:
            f.write(data)
    return path


def mosaic(z, x0, x1, y0, y1):
    """The heights of the tiles x0..x1, y0..y1 (inclusive) in metres."""
    def one(xy):
        x, y = xy
        a = np.asarray(Image.open(fetch(f"{TILES}{z}/{x}/{y}.png", f"dem/{z}-{x}-{y}.png")).convert("RGB"), dtype=np.float32)
        return xy, a[..., 0] * 256 + a[..., 1] + a[..., 2] / 256 - 32768
    out = np.zeros(((y1 - y0 + 1) * 256, (x1 - x0 + 1) * 256), np.float32)
    with ThreadPoolExecutor(12) as pool:
        for (x, y), h in pool.map(one, [(x, y) for x in range(x0, x1 + 1) for y in range(y0, y1 + 1)]):
            out[(y - y0) * 256:(y - y0 + 1) * 256, (x - x0) * 256:(x - x0 + 1) * 256] = h
    return out


def resample(z, x0, y0, dem, w, h, lon0, lon1, lat1, lat0):
    """From the web mercator of the tiles to degrees (bilinear)."""
    n = 256 * 2 ** z
    lon = lon0 + (np.arange(w) + .5) / w * (lon1 - lon0)
    lat = np.radians(np.clip(lat1 - (np.arange(h) + .5) / h * (lat1 - lat0), -85, 85))
    px = np.clip((lon + 180) / 360 * n - x0 * 256 - .5, 0, dem.shape[1] - 1.001)
    py = np.clip((1 - np.log(np.tan(lat) + 1 / np.cos(lat)) / math.pi) / 2 * n - y0 * 256 - .5, 0, dem.shape[0] - 1.001)
    ix, iy = px.astype(int), py.astype(int)
    fx, fy = (px - ix)[None, :].astype(np.float32), (py - iy)[:, None].astype(np.float32)
    a, b = dem[np.ix_(iy, ix)], dem[np.ix_(iy, ix + 1)]
    c, d = dem[np.ix_(iy + 1, ix)], dem[np.ix_(iy + 1, ix + 1)]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def shade(h, lon0, lon1, lat1, lat0, strength):
    rows, cols = h.shape
    lat = np.radians(lat1 - (np.arange(rows) + .5) / rows * (lat1 - lat0))
    my = (lat1 - lat0) / rows * 111320
    mx = np.maximum((lon1 - lon0) / cols * 111320 * np.cos(lat), my * .2)[:, None]
    up = np.where(h < 0, h * .25, h)                 # the sea floor only as a hint
    dy, dx = np.gradient(up)
    dx, dy = dx / mx * strength, dy / my * strength   # east, south
    light = np.array([-.5, -.6, .9]); light /= np.linalg.norm(light)   # from the north west, as on every map
    lit = (-dx * light[0] - dy * light[1] + light[2]) / np.sqrt(dx * dx + dy * dy + 1)
    return np.clip(128 + (lit - light[2]) * 210, 0, 255).astype(np.uint8)


def height(h):
    return np.where(h >= 0, 128 + np.sqrt(np.clip(h, 0, 5000) / 5000) * 127, 128 - np.sqrt(np.clip(-h, 0, 6000) / 6000) * 128).clip(0, 255).astype(np.uint8)


def modern(p):
    """Lakes that did not exist in the times of the Bible: reservoirs."""
    return p.get("featurecla") == "Reservoir" or any(n in str(p.get("name")) for n in ("Tharthar", "Razaza", "Razzaza", "Habbaniyah", "Milh"))


def shapes(name):
    """The rings and lines of a Natural Earth layer: (properties, [polygons of rings] or [lines])."""
    with open(fetch(f"{NE}{name}.geojson", f"{name}.geojson"), encoding="utf-8") as f:
        for ft in json.load(f)["features"]:
            g = ft["geometry"]
            if not g or modern(ft["properties"]): continue
            c = g["coordinates"]
            yield ft["properties"], {"Polygon": lambda: [c], "MultiPolygon": lambda: c, "LineString": lambda: [[c]], "MultiLineString": lambda: [[l] for l in c]}[g["type"]]()


def land_mask(w, h, lon0, lon1, lat1, lat0, land, lakes, min_lake):
    k = 3
    im = Image.new("L", (w * k, h * k), 0); d = ImageDraw.Draw(im)
    def at(ring): return [((p[0] - lon0) / (lon1 - lon0) * w * k, (lat1 - p[1]) / (lat1 - lat0) * h * k) for p in ring]
    for name, holes, fill in ((land, True, 255), (lakes, False, 0)):
        for _, polys in shapes(name):
            for poly in polys:
                xs = [p[0] for p in poly[0]]; ys = [p[1] for p in poly[0]]
                if max(xs) < lon0 or min(xs) > lon1 or max(ys) < lat0 or min(ys) > lat1: continue
                if fill == 0 and (max(xs) - min(xs)) * (max(ys) - min(ys)) < min_lake: continue
                d.polygon(at(poly[0]), fill=fill)
                if holes:
                    for r in poly[1:]: d.polygon(at(r), fill=0)
    return im.resize((w, h), Image.LANCZOS)


def simplify(pts, tol):
    """Douglas-Peucker."""
    if len(pts) < 3: return pts
    keep = [False] * len(pts); keep[0] = keep[-1] = True; stack = [(0, len(pts) - 1)]
    while stack:
        a, b = stack.pop()
        (x0, y0), (x1, y1) = pts[a], pts[b]; dx, dy = x1 - x0, y1 - y0; l = math.hypot(dx, dy); far, best = 0, -1
        for i in range(a + 1, b):
            x, y = pts[i]
            e = abs((x - x0) * dy - (y - y0) * dx) / l if l > 1e-9 else math.hypot(x - x0, y - y0)
            if e > far: far, best = e, i
        if far > tol: keep[best] = True; stack += [(a, best), (best, b)]
    return [p for p, k in zip(pts, keep) if k]


def runs(ring, inside):
    """The stretches of a line whose points are inside; the artificial edges at 180 degrees and the pole are left out."""
    run = []
    for a, b in zip(ring, ring[1:]):
        seam = (abs(a[0]) > 179.99 and abs(b[0]) > 179.99) or a[1] < -89 or b[1] < -89
        if seam or not (inside(a) or inside(b)):
            if len(run) > 1: yield run
            run = []; continue
        if not run: run = [tuple(a[:2])]
        run.append(tuple(b[:2]))
    if len(run) > 1: yield run


def write_lines(path):
    """
    gzip of: uint32 count, then per line: byte kind (0 coast of the world, 1 coast of the world inside the region, 2 fine coast of the region,
    3 river of the region), uint16 count of points, points as int16 longitude * 180, int16 latitude * 360. Lines have at most 48 points (each
    can be skipped on its own when it is out of sight).
    """
    region = lambda p: LON0 + .3 <= p[0] <= LON1 - .3 and LAT0 + .3 <= p[1] <= LAT1 - .3
    lines = []
    def add(kind, line, tol):
        line = simplify(line, tol)
        for i in range(0, max(1, len(line) - 1), 47): lines.append((kind, line[i:i + 48]))
    def rings(layer, min_area=0):
        for prop, polys in shapes(layer):
            for poly in polys:
                for r in poly:
                    xs = [p[0] for p in r]; ys = [p[1] for p in r]
                    if (max(xs) - min(xs)) * (max(ys) - min(ys)) >= min_area: yield prop, r
    for layer, area in (("ne_50m_land", .15), ("ne_50m_lakes", 3)):
        for _, r in rings(layer, area):
            for run in runs(r, lambda p: not region(p)): add(0, run, .06)
            for run in runs(r, region): add(1, run, .06)
    for layer, area in (("ne_10m_land", .0008), ("ne_10m_lakes", .008)):
        for _, r in rings(layer, area):
            for run in runs(r, region): add(2, run, .007)
    names = {"Nile", "Jordan", "Euphrates", "Tigris", "Shatt al Arab", "Damietta Branch", "Rosetta Branch", "White Nile", "Blue Nile"}
    seen = set()
    for prop, polys in shapes("ne_10m_rivers_lake_centerlines"):
        n = prop.get("name_en") or prop.get("name") or ""
        if (prop.get("scalerank") or 9) > 7 and n not in names or "Canal" in n or "Channel" in n: continue   # canals are of our time
        for poly in polys:
            for run in runs(poly[0], region): add(3, run, .01); seen.add(n)
    out = bytearray(struct.pack("<I", len(lines)))
    for kind, line in lines:
        out += struct.pack("<BH", kind, len(line))
        for x, y in line: out += struct.pack("<hh", max(-32400, min(32400, round(x * 180))), round(y * 360))
    with gzip.GzipFile(path, "wb", 9, mtime=0) as f: f.write(out)
    print(len(lines), "lines,", sum(len(l) for _, l in lines), "points; rivers:", sorted(filter(None, seen))[:60])


def picture(name, z, x0, x1, y0, y1, w, h, box, land, lakes, min_lake, strength):
    lon0, lon1, lat1, lat0 = box
    dem = resample(z, x0, y0, mosaic(z, x0, x1, y0, y1), w, h, lon0, lon1, lat1, lat0)
    Image.fromarray(shade(dem, lon0, lon1, lat1, lat0, strength)).save(os.path.join(OUT, name + "-shade.jpg"), quality=78, optimize=True)
    Image.fromarray(height(dem)).resize((w // 2, h // 2), Image.BILINEAR).save(os.path.join(OUT, name + "-height.jpg"), quality=78, optimize=True)
    land_mask(w, h, lon0, lon1, lat1, lat0, land, lakes, min_lake).quantize(16, dither=Image.NONE).convert("L").save(os.path.join(OUT, name + "-land.png"), optimize=True)


os.makedirs(OUT, exist_ok=True)
picture("world", 3, 0, 7, 0, 7, 2048, 1024, (-180., 180., 90., -90.), "ne_50m_land", "ne_50m_lakes", 1.5, 14)
tx = lambda lon: int((lon + 180) / 360 * 64)
ty = lambda lat: int((1 - math.log(math.tan(math.radians(lat)) + 1 / math.cos(math.radians(lat))) / math.pi) / 2 * 64)
picture("region", 6, tx(LON0), tx(LON1), ty(LAT1), ty(LAT0), 1760, 1040, (LON0, LON1, LAT1, LAT0), "ne_10m_land", "ne_10m_lakes", .01, 5)
write_lines(os.path.join(OUT, "lines.bin.gz"))
