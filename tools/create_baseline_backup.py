import os
import zipfile
import datetime

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
BACKUP_DIR = os.path.join(PROJECT_ROOT, "artifacts", "backups")
os.makedirs(BACKUP_DIR, exist_ok=True)

timestamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
zip_path = os.path.join(BACKUP_DIR, f"baseline_backup_{timestamp}.zip")

include_dirs = ["src", "tests", "tools", "docs"]
include_files = ["NovaLive.slnx", "CMakeLists.txt", "Directory.Packages.props", "README.md"]
exclude_dirs = {"bin", "obj", "build", "x64", ".vs", ".git", "packages"}

file_count = 0
total_size = 0

with zipfile.ZipFile(zip_path, "w", compression=zipfile.ZIP_DEFLATED) as z:
    for f in include_files:
        full_path = os.path.join(PROJECT_ROOT, f)
        if os.path.exists(full_path):
            z.write(full_path, arcname=f)
            file_count += 1
            total_size += os.path.getsize(full_path)

    for d in include_dirs:
        full_d = os.path.join(PROJECT_ROOT, d)
        if not os.path.exists(full_d):
            continue
        for root, dirs, files in os.walk(full_d):
            # Prune excluded directories
            dirs[:] = [x for x in dirs if x not in exclude_dirs]
            for file in files:
                file_path = os.path.join(root, file)
                rel_path = os.path.relpath(file_path, PROJECT_ROOT)
                z.write(file_path, arcname=rel_path)
                file_count += 1
                total_size += os.path.getsize(file_path)

print(f"[+] Baseline backup archive created: {zip_path}")
print(f"    Archived {file_count} files ({total_size:,} bytes uncompressed, {os.path.getsize(zip_path):,} bytes compressed)")
