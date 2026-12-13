# -*- coding: utf-8 -*-
import pathlib, shutil, subprocess, sys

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
if not seed_vpp.exists():
    shutil.copy2(r"C:\Users\nguye\AppData\Roaming\VisualParadigm\ws\.vpprefdata\.systemproject.vpp", seed_vpp)

vpp_path = BASE / "PatrolLine_UML_VP18.vpp"
png_dir = BASE / "png"
if vpp_path.exists():
    vpp_path.unlink()

plugin_bat = str(VP / "scripts" / "Plugin.bat")
r2 = subprocess.run(
    [plugin_bat, "-project", str(seed_vpp), "-pluginid", "com.patrolline.vp.generator", "-pluginargs", f"-vpp {vpp_path} -pngdir {png_dir}"],
    cwd=str(VP / "scripts"), capture_output=True, text=True, timeout=180
)
print("Plugin.bat rc=", r2.returncode)
print("STDOUT:\n", r2.stdout)
print("STDERR:\n", r2.stderr)

assert vpp_path.exists() and vpp_path.stat().st_size > 50000, f"Missing/small VPP: {vpp_path}"
print(f"VERIFIED VPP: {vpp_path} ({vpp_path.stat().st_size} bytes)")
