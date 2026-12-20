# -*- coding: utf-8 -*-
import pathlib
import shutil
import subprocess
import sys

BASE = pathlib.Path(r"E:\Unity\Project\Police-Simulation\Docs\VisualParadigm")
VP = pathlib.Path(r"E:\Visual Paradigm 18.0")
VP_JAVA = str(VP / "jre" / "bin" / "java.exe")
ECJ = str(BASE / "tools" / "ecj.jar")
OPENAPI = str(VP / "lib" / "openapi.jar")
SRC_FILES = [str(p) for p in sorted((BASE / "src" / "com" / "patrolline" / "vp").glob("*.java"))]
CLS_DIR = BASE / "plugin" / "com.patrolline.vp.generator" / "classes"

if CLS_DIR.exists():
    shutil.rmtree(CLS_DIR)
CLS_DIR.mkdir(parents=True)

r = subprocess.run(
    [VP_JAVA, "-jar", ECJ, "-11", "-encoding", "UTF-8", "-cp", OPENAPI, "-d", str(CLS_DIR), *SRC_FILES],
    capture_output=True, text=True,
)
print("ECJ rc=", r.returncode)
if r.stdout:
    print("ECJ STDOUT:\n", r.stdout)
if r.stderr:
    print("ECJ STDERR:\n", r.stderr)
if r.returncode != 0:
    sys.exit(r.returncode)

vp_plugins_extra = pathlib.Path(r"E:\Visual Paradigm 18.0\plugins\com.patrolline.vp.generator")
if vp_plugins_extra.exists():
    shutil.rmtree(vp_plugins_extra)

appdata_plg = pathlib.Path(r"C:\Users\nguye\AppData\Roaming\VisualParadigm\plugins\com.patrolline.vp.generator")
if appdata_plg.exists():
    shutil.rmtree(appdata_plg)
appdata_plg.parent.mkdir(parents=True, exist_ok=True)
shutil.copytree(BASE / "plugin" / "com.patrolline.vp.generator", appdata_plg)
print("Installed plugin to:", appdata_plg)

seed_vpp = BASE / "tools" / "seed.vpp"
if not seed_vpp.exists():
    shutil.copy2(r"C:\Users\nguye\AppData\Roaming\VisualParadigm\ws\.vpprefdata\.systemproject.vpp", seed_vpp)

spec_json = BASE / "tools" / "ch3_spec.json"
vpp_path = BASE / "PatrolLine_Chuong3_Full_VP18.vpp"
png_dir = BASE / "Chuong3_png"
if vpp_path.exists():
    vpp_path.unlink()
if png_dir.exists():
    shutil.rmtree(png_dir)
png_dir.mkdir(parents=True)

plugin_bat = str(VP / "scripts" / "Plugin.bat")
r2 = subprocess.run(
    [
        plugin_bat,
        "-project", str(seed_vpp),
        "-pluginid", "com.patrolline.vp.generator",
        "-pluginargs", f"-mode ch3all -spec {spec_json} -vpp {vpp_path} -pngdir {png_dir}",
    ],
    cwd=str(VP / "scripts"), capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300,
)
print("Plugin.bat rc=", r2.returncode)
print("STDOUT:\n", r2.stdout[-6000:])
if r2.stderr:
    print("STDERR:\n", r2.stderr[-2000:])

assert r2.returncode == 0, f"Plugin.bat failed with rc={r2.returncode}"
assert vpp_path.exists() and vpp_path.stat().st_size > 100000, f"Missing/small VPP: {vpp_path}"
pngs = sorted(png_dir.glob("*.png"))
print(f"VERIFIED VPP: {vpp_path} ({vpp_path.stat().st_size} bytes)")
print(f"VERIFIED PNGs: {len(pngs)} files in {png_dir}")
for p in pngs:
    print(f"  - {p.name} ({p.stat().st_size} bytes)")
