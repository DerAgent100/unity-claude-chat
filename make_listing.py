"""Writes index.json (VPM listing) and index.html for one release zip: python make_listing.py <zip>"""
import hashlib, json, sys, urllib.parse, zipfile

BASE = "https://deragent100.github.io/unity-claude-chat/"
data = open(sys.argv[1], "rb").read()
package = json.loads(zipfile.ZipFile(sys.argv[1]).read("package.json"))
package["zipSHA256"] = hashlib.sha256(data).hexdigest()
listing = {"name": "DerAgent100 Packages", "id": "com.deragent100.vpm", "author": "DerAgent100", "url": BASE + "index.json",
           "packages": {package["name"]: {"versions": {package["version"]: package}}}}
json.dump(listing, open("index.json", "w", encoding="utf-8"), indent=2, ensure_ascii=False)
add = "vcc://vpm/addRepo?url=" + urllib.parse.quote(BASE + "index.json", safe="")
open("index.html", "w", encoding="utf-8").write(f"""<!doctype html>
<html lang="de"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>Claude Code Chat für Unity (inoffiziell)</title>
<body style="font-family:sans-serif;max-width:36em;margin:3em auto;padding:0 1em">
<h1>Claude Code Chat für Unity</h1>
<p>Inoffizielles Tool. / Unofficial tool.</p>
<p><a href="{add}">Zu VCC hinzufügen / Add to VCC</a></p>
<p>Adresse / Address: <code>{BASE}index.json</code></p>
<p><a href="https://github.com/DerAgent100/unity-claude-chat">Anleitung / Instructions</a></p>
""")
