"""Fetch OpenStreetMap features of the Rajshahi University campus (Overpass). Data (c) OpenStreetMap contributors, ODbL."""
import json, sys, urllib.parse, urllib.request

S, N, W, E = 24.3615, 24.3805, 88.6230, 88.6590   # campus bbox + margin
Q = f"""
[out:json][timeout:120];
(
  way["building"]({S},{W},{N},{E});
  relation["building"]({S},{W},{N},{E});
  way["highway"]({S},{W},{N},{E});
  way["landuse"]({S},{W},{N},{E});
  relation["landuse"]({S},{W},{N},{E});
  way["leisure"]({S},{W},{N},{E});
  relation["leisure"]({S},{W},{N},{E});
  way["natural"]({S},{W},{N},{E});
  relation["natural"]({S},{W},{N},{E});
  way["water"]({S},{W},{N},{E});
  way["waterway"]({S},{W},{N},{E});
  way["amenity"]({S},{W},{N},{E});
  way["man_made"]({S},{W},{N},{E});
  way["historic"]({S},{W},{N},{E});
  way["tourism"]({S},{W},{N},{E});
  way["barrier"]({S},{W},{N},{E});
  node["natural"="tree"]({S},{W},{N},{E});
  node["historic"]({S},{W},{N},{E});
  node["tourism"]({S},{W},{N},{E});
  node["memorial"]({S},{W},{N},{E});
  node["amenity"]({S},{W},{N},{E});
);
out body geom;
"""
SERVERS = ['https://overpass-api.de/api/interpreter', 'https://overpass.kumi.systems/api/interpreter']
for url in SERVERS:
    try:
        req = urllib.request.Request(url, data=urllib.parse.urlencode({'data': Q}).encode(),
                                     headers={'User-Agent': 'dice-mania-campus-fetch/1.0'})
        with urllib.request.urlopen(req, timeout=180) as r:
            data = json.loads(r.read())
        break
    except Exception as e:
        print('failed', url, e, file=sys.stderr)
else:
    sys.exit('all Overpass servers failed')
json.dump(data, open(sys.argv[1], 'w', encoding='utf-8'))
from collections import Counter
c = Counter()
for el in data['elements']:
    t = el.get('tags', {})
    k = next((k for k in ('building', 'highway', 'landuse', 'leisure', 'natural', 'water', 'waterway', 'amenity', 'man_made', 'historic', 'tourism', 'barrier') if k in t), '?')
    c[(el['type'], k)] += 1
for k, v in sorted(c.items()): print(k, v)
