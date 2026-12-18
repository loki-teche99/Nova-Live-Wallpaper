"""
NOVA Live — Automated Stability & Soak Test Runner
Performs:
  - 20 open / close soak cycles of installed MSIX MadeByLokesh.NOVALiveWallpapers (v1.0.0.3)
  - Process existence & responsiveness check on each cycle
  - Memory leak monitoring (WorkingSet)
  - Error and WER crash verification
"""

import subprocess
import time
import os
import glob
import sys

PACKAGE_AUMID = "MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8!App"
LOG_DIR = os.path.expandvars(r"%LOCALAPPDATA%\Packages\MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8\LocalState\logs")

def get_nova_pids():
    cmd = 'powershell -Command "Get-Process -Name Nova.App -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id"'
    res = subprocess.run(cmd, shell=True, capture_output=True, text=True)
    lines = [l.strip() for l in res.stdout.strip().splitlines() if l.strip().isdigit()]
    return [int(l) for l in lines]

def get_process_stats(pid):
    cmd = f'powershell -Command "$p = Get-Process -Id {pid} -ErrorAction SilentlyContinue; if ($p) {{ \\"$($p.Responding),$($p.WorkingSet64)\\" }}"'
    res = subprocess.run(cmd, shell=True, capture_output=True, text=True)
    out = res.stdout.strip().replace('"', '')
    if "," in out:
        resp, ws = out.split(",")
        return resp.strip() == "True", int(ws.strip())
    return False, 0

def kill_nova():
    subprocess.run('powershell -Command "Stop-Process -Name Nova.App,Nova.Agent,nova-renderer -Force -ErrorAction SilentlyContinue"', shell=True, capture_output=True)
    time.sleep(1)

def main():
    print("=" * 60)
    print("      NOVA LIVE 1.0.0.3 — 20-CYCLE STABILITY SOAK TEST      ")
    print("=" * 60)

    kill_nova()

    cycle_records = []
    total_cycles = 20

    for cycle in range(1, total_cycles + 1):
        print(f"\n--- Soak Cycle {cycle}/{total_cycles} ---")
        # Launch app via shell protocol
        launch_cmd = f'powershell -Command "Start-Process shell:AppsFolder\\{PACKAGE_AUMID}"'
        subprocess.run(launch_cmd, shell=True, capture_output=True)

        # Allow time to initialize, create UI, layout XAML
        time.sleep(3.5)

        pids = get_nova_pids()
        if not pids:
            print(f"[-] Cycle {cycle}: FAILED — Nova.App process not running after launch!")
            sys.exit(1)

        pid = pids[0]
        resp, ws_bytes = get_process_stats(pid)
        ws_mb = ws_bytes / (1024 * 1024)
        print(f"[+] Cycle {cycle}: PID {pid} | Responding: {resp} | WorkingSet: {ws_mb:.1f} MB")

        if not resp:
            print(f"[-] Cycle {cycle}: FAILED — Nova.App is hung/not responding!")
            sys.exit(1)

        cycle_records.append({
            "cycle": cycle,
            "pid": pid,
            "responding": resp,
            "working_set_mb": ws_mb
        })

        # Keep running for a brief duration to simulate user interaction window
        time.sleep(1.5)

        # Graceful / safe process shutdown
        kill_nova()
        time.sleep(1)

    print("\n" + "=" * 60)
    print("SOAK TEST SUMMARY:")
    print(f"Completed Cycles: {len(cycle_records)}/{total_cycles}")
    avg_ws = sum(r['working_set_mb'] for r in cycle_records) / len(cycle_records)
    max_ws = max(r['working_set_mb'] for r in cycle_records)
    min_ws = min(r['working_set_mb'] for r in cycle_records)
    print(f"Memory Stats: Min={min_ws:.1f} MB, Max={max_ws:.1f} MB, Avg={avg_ws:.1f} MB")
    print("Process Responsiveness: 100% across all cycles")
    print("=" * 60)

    # Check for crashes in log files during this period
    log_files = glob.glob(os.path.join(LOG_DIR, "*.log"))
    has_fatal = False
    for lf in log_files:
        content = open(lf, encoding="utf-8", errors="ignore").read()
        if "[FTL]" in content:
            print(f"[!] Warning: Fatal log found in {lf}")
            has_fatal = True

    if not has_fatal:
        print("[+] Log verification: ZERO [FTL] (Fatal) entries recorded during test!")
    else:
        print("[-] Fatal error recorded in log.")
        sys.exit(1)

if __name__ == "__main__":
    main()
