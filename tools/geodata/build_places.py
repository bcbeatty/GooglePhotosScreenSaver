"""Builds src/PhotoWallpaper.Core/Geo/places.tsv.gz, the offline place list used to turn a photo's
GPS position into "City, State, Country".

Source: rg_cities1000.csv from the reverse_geocoder package on PyPI (pip download reverse_geocoder),
which is GeoNames' cities1000 list (every place with 1,000+ people) with first-level region names
resolved. GeoNames data is licensed CC BY 4.0: https://www.geonames.org/

Populations come from cities1000.json in the geonamescache package on PyPI (pip download geonamescache,
MIT licence; also GeoNames data). They let big cities win over a nearby small town when a photo was taken
inside the city but closer to the neighbour's centre point (e.g. Times Square vs. a town across the river).

Usage: python3 -I tools/geodata/build_places.py rg_cities1000.csv cities1000.json src/PhotoWallpaper.Core/Geo/places.tsv.gz
"""
import csv
import gzip
import json
import math
import sys


def load_populations(path: str):
    """Index geonamescache's cities by (country, rounded position) and by (country, name)."""
    with open(path, encoding="utf-8") as f:
        cities = json.load(f)
    by_position = {}
    by_name = {}
    for c in cities.values():
        cc = c["countrycode"].upper()
        pop = int(c.get("population") or 0)
        by_position[(cc, round(c["latitude"], 2), round(c["longitude"], 2))] = pop
        by_name.setdefault((cc, c["name"].lower()), []).append((c["latitude"], c["longitude"], pop))
    return by_position, by_name


def find_population(index, cc: str, name: str, lat: float, lon: float) -> int:
    by_position, by_name = index
    pop = by_position.get((cc, round(lat, 2), round(lon, 2)))
    if pop is not None:
        return pop
    # Same name in the same country within ~5 km (positions can differ slightly between the two lists).
    best = None
    for (clat, clon, cpop) in by_name.get((cc, name.lower()), []):
        d = math.hypot(clat - lat, (clon - lon) * math.cos(math.radians(lat)))
        if d < 0.05 and (best is None or d < best[0]):
            best = (d, cpop)
    return best[1] if best else 0


def main(source: str, populations: str, destination: str) -> None:
    index = load_populations(populations)
    rows = 0
    with_population = 0
    # mtime=0 keeps the output byte-identical between runs.
    with open(source, newline="", encoding="utf-8") as f, \
         gzip.GzipFile(destination, "wb", compresslevel=9, mtime=0) as raw:
        out = __import__("io").TextIOWrapper(raw, encoding="utf-8", newline="\n")
        out.write("# lat\tlon\tname\tregion\tcountry\tpopulation  (GeoNames cities1000, CC BY 4.0, https://www.geonames.org/)\n")
        for row in csv.DictReader(f):
            name = row["name"].strip()
            if not name:
                continue
            lat, lon, cc = float(row["lat"]), float(row["lon"]), row["cc"].strip().upper()
            population = find_population(index, cc, name, lat, lon)
            with_population += population > 0
            fields = [
                f"{lat:.4f}",
                f"{lon:.4f}",
                name,
                row["admin1"].strip(),
                cc,
                str(population),
            ]
            out.write("\t".join(v.replace("\t", " ") for v in fields) + "\n")
            rows += 1
        out.flush()
    print(f"wrote {rows} places ({with_population} with a population) to {destination}")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2], sys.argv[3])
