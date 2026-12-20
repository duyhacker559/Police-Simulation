# -*- coding: utf-8 -*-
import pathlib, shutil, subprocess, sys

BASE = pathlib.Path(r"E:\Unity\Project\Police-Simulation\Docs\VisualParadigm")
OUT_BASE = pathlib.Path(r"E:\Unity\Project\Police-Simulation\Docs\Class_Diagrams_PatrolLine\vp")
MMD_DIR = pathlib.Path(r"E:\Unity\Project\Police-Simulation\Docs\Class_Diagrams_PatrolLine\mermaid")
VP = pathlib.Path(r"E:\Visual Paradigm 18.0")
VP_JAVA = str(VP / "jre" / "bin" / "java.exe")
ECJ = str(BASE / "tools" / "ecj.jar")
OPENAPI = str(VP / "lib" / "openapi.jar")
SRC_FILES = [str(p) for p in sorted((BASE / "src" / "com" / "patrolline" / "vp").glob("*.java"))]
CLS_DIR = BASE / "plugin" / "com.patrolline.vp.generator" / "classes"

if CLS_DIR.exists():
    shutil.rmtree(CLS_DIR)
CLS_DIR.mkdir(parents=True)

r = subprocess.run([VP_JAVA, "-jar", ECJ, "-11", "-encoding", "UTF-8", "-cp", OPENAPI, "-d", str(CLS_DIR), *SRC_FILES],
                   capture_output=True, text=True)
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
OUT_BASE.mkdir(parents=True, exist_ok=True)
vpp_path = OUT_BASE / "PatrolLine_ClassDiagrams_VP18.vpp"
png_dir = OUT_BASE / "png"
png_dir.mkdir(parents=True, exist_ok=True)
if vpp_path.exists():
    vpp_path.unlink()

plugin_bat = str(VP / "scripts" / "Plugin.bat")
pargs = f"-mode mermaid11 -mmddir {MMD_DIR} -vpp {vpp_path} -pngdir {png_dir}"
r2 = subprocess.run(
    [plugin_bat, "-project", str(seed_vpp), "-pluginid", "com.patrolline.vp.generator", "-pluginargs", pargs],
    cwd=str(VP / "scripts"), capture_output=True, text=True, timeout=240
)
print("Plugin.bat rc=", r2.returncode)
print("STDOUT:\n", r2.stdout)
print("STDERR:\n", r2.stderr)

assert vpp_path.exists() and vpp_path.stat().st_size > 50000, f"Missing/small VPP: {vpp_path}"
print(f"VERIFIED VPP: {vpp_path} ({vpp_path.stat().st_size:,} bytes)")

expected = [
    "02_Inventory.png", "03_Combat.png", "04_Enemy.png", "05_NPC.png",
    "06_MinorCase.png", "07_MajorCase.png", "08_Criminal.png",
    "09a_Interrogation_Pipeline.png", "09b_Interrogation_RAG.png",
    "09c_Interrogation_Data.png", "11_Network.png",
]
import struct
for name in expected:
    fp = png_dir / name
    assert fp.exists() and fp.stat().st_size > 5000, f"Missing/small PNG: {fp}"
    data = fp.read_bytes()
    w, h = struct.unpack(">II", data[16:24])
    print(f"  [OK] {name:34s} {w:4d}x{h:<4d}  ({fp.stat().st_size:,} bytes)")
