"""
NOVA Live — Official Store & Local Test Release Packager
Generates:
  1. artifacts/store-release/NOVA-Live-Wallpapers.msixupload (Store submission package)
  2. artifacts/store-release/MadeByLokesh.NOVALiveWallpapers_1.0.0.0_x64.msix (Unsigned MSIX)
  3. artifacts/store-release/MadeByLokesh.NOVALiveWallpapers_1.0.0.0_x64.appxsym (Symbol package)
  4. artifacts/local-test/NOVA-Live-Wallpapers-Test-x64.msix (Dev-signed MSIX for local testing)
  5. artifacts/local-test/NOVA-Live-Wallpapers-Test.cer (Public test certificate for local machine trust)
"""

import os
import shutil
import subprocess
import sys
import zipfile

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
APP_CSPROJ = os.path.join(PROJECT_ROOT, "src", "managed", "Nova.App", "Nova.App.csproj")
STORE_DIR = os.path.join(PROJECT_ROOT, "artifacts", "store-release")
TEST_DIR = os.path.join(PROJECT_ROOT, "artifacts", "local-test")

SIGNTOOL = r"C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\signtool.exe"

def run_cmd(cmd, cwd=PROJECT_ROOT):
    print(f"[*] Executing: {cmd}")
    res = subprocess.run(cmd, shell=True, cwd=cwd, capture_output=True, text=True)
    if res.returncode != 0:
        print(f"[!] Error (exit {res.returncode}):\n{res.stdout}\n{res.stderr}")
        sys.exit(res.returncode)
    print(res.stdout.strip())
    return res.stdout

def main():
    os.makedirs(STORE_DIR, exist_ok=True)
    os.makedirs(TEST_DIR, exist_ok=True)

    version = "1.0.10.0"
    msix_name = f"MadeByLokesh.NOVALiveWallpapers_{version}_x64.msix"
    store_msix_path = os.path.join(STORE_DIR, msix_name)
    appxsym_name = f"MadeByLokesh.NOVALiveWallpapers_{version}_x64.appxsym"
    appxsym_path = os.path.join(STORE_DIR, appxsym_name)
    store_upload_path = os.path.join(STORE_DIR, "NOVA-Live-Wallpapers.msixupload")

    test_msix_path = os.path.join(TEST_DIR, "NOVA-Live-Wallpapers-Test-x64.msix")
    test_msix_ver_path = os.path.join(TEST_DIR, f"NOVA-Live-Wallpapers-Test-x64-{version}.msix")
    test_cer_path = os.path.join(TEST_DIR, "NOVA-Live-Wallpapers-Test.cer")
    test_pfx_path = os.path.join(TEST_DIR, "temp_devcert.pfx")

    # 1. Build & Package Release MSIX via WinApp CLI (Unsigned for Store)
    print("\n--- STEP 1: Building Store Release MSIX Package ---")
    run_cmd(f'winapp package "{APP_CSPROJ}" -c Release --no-sign --output "{store_msix_path}"')

    if not os.path.exists(store_msix_path):
        print(f"[!] Target package not found at: {store_msix_path}")
        sys.exit(1)

    print(f"[+] Verified Store MSIX generated at: {store_msix_path} ({os.path.getsize(store_msix_path):,} bytes)")

    # 2. Verify Store MSIX Package Contents
    print("\n--- STEP 2: Verifying MSIX Payload Integrity ---")
    with zipfile.ZipFile(store_msix_path, "r") as z:
        entries = set(z.namelist())
        manifest_data = z.read("AppxManifest.xml").decode("utf-8")

        required_files = [
            "AppxManifest.xml",
            "Nova.App.exe",
            "Nova.Agent.exe",
            "Nova.Agent.deps.json",
            "Serilog.Sinks.Console.dll",
            "nova-renderer.exe",
            "Assets/StoreLogo.png",
            "Assets/Square150x150Logo.scale-200.png",
            "Assets/Square44x44Logo.scale-200.png",
            "packages/web-runtime/aurora-particles.html",
            "samples/aurora-borealis/index.html"
        ]

        for req in required_files:
            if req not in entries:
                print(f"[!] ERROR: Missing required packaged file: {req}")
                sys.exit(1)
            print(f"  [x] Verified packaged: {req}")

        # Check fullTrustProcess in manifest
        assert 'Category="windows.fullTrustProcess"' in manifest_data, "Manifest missing windows.fullTrustProcess extension!"
        assert 'Executable="Nova.Agent.exe"' in manifest_data, "Manifest missing Executable='Nova.Agent.exe'!"
        print("  [x] Verified windows.fullTrustProcess extension for Nova.Agent.exe in manifest!")

        # Check identity values in manifest
        assert 'Name="MadeByLokesh.NOVALiveWallpapers"' in manifest_data, "Manifest Name mismatch!"
        assert 'Publisher="CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A"' in manifest_data, "Publisher mismatch!"
        assert '<DisplayName>NOVA Live Wallpapers</DisplayName>' in manifest_data or 'DisplayName="NOVA Live Wallpapers"' in manifest_data, "DisplayName mismatch!"
        assert '<PublisherDisplayName>MadeByLokesh</PublisherDisplayName>' in manifest_data or 'PublisherDisplayName="MadeByLokesh"' in manifest_data, "PublisherDisplayName mismatch!"
        assert f'Version="{version}"' in manifest_data, f"Version mismatch! Expected {version} in manifest"
        print("  [x] All manifest identity fields verified against Partner Center!")

    # 3. Build Symbol Package (.appxsym)
    print("\n--- STEP 3: Building Symbol Package (.appxsym) ---")
    pdb_sources = [
        os.path.join(PROJECT_ROOT, "src", "managed", "Nova.App", "bin", "x64", "Release", "net10.0-windows10.0.26100.0", "win-x64", "Nova.App.pdb"),
        os.path.join(PROJECT_ROOT, "src", "managed", "Nova.Agent", "bin", "Release", "net10.0", "win-x64", "Nova.Agent.pdb"),
        os.path.join(PROJECT_ROOT, "src", "managed", "Nova.Core", "bin", "Release", "net10.0", "Nova.Core.pdb"),
        os.path.join(PROJECT_ROOT, "src", "managed", "Nova.Library", "bin", "Release", "net10.0", "Nova.Library.pdb"),
        os.path.join(PROJECT_ROOT, "src", "managed", "Nova.Power", "bin", "Release", "net10.0", "Nova.Power.pdb"),
        os.path.join(PROJECT_ROOT, "src", "managed", "Nova.Contracts", "bin", "Release", "net10.0", "Nova.Contracts.pdb"),
        os.path.join(PROJECT_ROOT, "build", "native", "Release", "nova-renderer.pdb")
    ]

    with zipfile.ZipFile(appxsym_path, "w", compression=zipfile.ZIP_DEFLATED) as sym_zip:
        for pdb in pdb_sources:
            if os.path.exists(pdb):
                sym_zip.write(pdb, arcname=os.path.basename(pdb))
                print(f"  [+] Added symbol: {os.path.basename(pdb)} ({os.path.getsize(pdb):,} bytes)")

    print(f"[+] Created Symbol Package at: {appxsym_path} ({os.path.getsize(appxsym_path):,} bytes)")

    # 4. Create Store Submission Package (.msixupload)
    print("\n--- STEP 4: Creating Store Submission Archive (.msixupload) ---")
    with zipfile.ZipFile(store_upload_path, "w", compression=zipfile.ZIP_DEFLATED) as upload_zip:
        upload_zip.write(store_msix_path, arcname=msix_name)
        upload_zip.write(appxsym_path, arcname=appxsym_name)

    print(f"[+] Created Store Upload Package: {store_upload_path} ({os.path.getsize(store_upload_path):,} bytes)")

    # 5. Create Local Test Package & Sign with Matched Development Certificate
    print("\n--- STEP 5: Generating Signed Local Test Package ---")
    trusted_thumb = "BED048DCE7E72E0CEA1F702393EFD94CE2C034CD"
    
    # Copy store MSIX to local test MSIX
    shutil.copyfile(store_msix_path, test_msix_path)

    # Check if trusted cert is in user store
    check_store = subprocess.run(
        f'powershell -Command "Test-Path Cert:\\CurrentUser\\My\\{trusted_thumb}"',
        shell=True, capture_output=True, text=True
    )

    if "True" in check_store.stdout:
        print(f"[*] Signing with trusted installed certificate: {trusted_thumb}")
        run_cmd(f'"{SIGNTOOL}" sign /fd SHA256 /sha1 {trusted_thumb} /s My "{test_msix_path}"')
    else:
        cert_pwd = "NovaDevPass2026!"
        run_cmd(
            f'winapp cert generate --publisher "CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A" '
            f'--output "{test_pfx_path}" --password "{cert_pwd}" --export-cer --if-exists overwrite'
        )
        gen_cer = test_pfx_path.replace(".pfx", ".cer")
        if os.path.exists(gen_cer):
            shutil.move(gen_cer, test_cer_path)
        run_cmd(
            f'"{SIGNTOOL}" sign /fd SHA256 /a /f "{test_pfx_path}" /p "{cert_pwd}" "{test_msix_path}"'
        )
        if os.path.exists(test_pfx_path):
            os.remove(test_pfx_path)

    shutil.copyfile(test_msix_path, test_msix_ver_path)
    signed_official_name = os.path.join(TEST_DIR, f"MadeByLokesh.NOVALiveWallpapers_{version}_x64.msix")
    shutil.copyfile(test_msix_path, signed_official_name)
    print(f"[+] Local Test MSIX signed successfully: {test_msix_path}")
    print(f"[+] Versioned Local Test MSIX created: {test_msix_ver_path}")
    print(f"[+] Official-named Signed MSIX created: {signed_official_name}")

    print("\n========================================================")
    print("      ALL RELEASE DELIVERABLES GENERATED SUCCESSFULLY   ")
    print("========================================================")
    print(f"1. Store Submission Package : {store_upload_path}")
    print(f"2. Store MSIX Package       : {store_msix_path}")
    print(f"3. Symbol Package           : {appxsym_path}")
    print(f"4. Local Test Signed MSIX   : {test_msix_path}")
    print(f"5. Versioned Test MSIX      : {test_msix_ver_path}")
    print(f"6. Local Trust Certificate  : {test_cer_path}")

if __name__ == "__main__":
    main()
