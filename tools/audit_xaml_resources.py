import os
import re
import xml.etree.ElementTree as ET

PROJECT_ROOT = r"c:\Users\lokes\Documents\Walli Live"
APP_DIR = os.path.join(PROJECT_ROOT, "src", "managed", "Nova.App")

# 1. Collect all defined keys in NovaAurora.xaml and App.xaml
defined_keys = set()

def collect_defined_keys(file_path):
    with open(file_path, "r", encoding="utf-8") as f:
        content = f.read()
    # Find x:Key="..."
    keys = re.findall(r'x:Key="([^"]+)"', content)
    for k in keys:
        defined_keys.add(k)

nova_aurora = os.path.join(APP_DIR, "Themes", "NovaAurora.xaml")
app_xaml = os.path.join(APP_DIR, "App.xaml")

collect_defined_keys(nova_aurora)
collect_defined_keys(app_xaml)

print(f"Total defined keys in NovaAurora and App.xaml: {len(defined_keys)}")
for k in sorted(defined_keys):
    if "Brush" in k or "Color" in k:
        print(f"  Defined: {k}")

# 2. Scan all XAML files for {StaticResource ...}
static_res_pattern = re.compile(r'\{StaticResource\s+([^,\}]+)[\s,\}]')
theme_res_pattern = re.compile(r'\{ThemeResource\s+([^,\}]+)[\s,\}]')

missing = []

for root, dirs, files in os.walk(APP_DIR):
    if "bin" in root or "obj" in root:
        continue
    for file in files:
        if file.endswith(".xaml"):
            path = os.path.join(root, file)
            with open(path, "r", encoding="utf-8") as f:
                content = f.read()
            
            # Find local keys defined in this file
            local_keys = set(re.findall(r'x:Key="([^"]+)"', content))
            
            sr_matches = static_res_pattern.findall(content)
            for ref in sr_matches:
                ref = ref.strip()
                if ref not in defined_keys and ref not in local_keys:
                    missing.append((file, ref, "StaticResource"))

print("\n--- AUDIT RESULTS FOR STATICRESOURCE REFERENCES ---")
if not missing:
    print("[+] No missing StaticResource references found!")
else:
    print(f"[!] Found {len(missing)} potentially unresolved StaticResource references:")
    for file, ref, typ in missing:
        print(f"  File: {file} -> Missing: {ref}")
