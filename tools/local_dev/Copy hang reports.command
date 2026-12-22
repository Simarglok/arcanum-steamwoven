#!/bin/bash
# ARC-DEV-3495: double-click after a macOS hang and reboot; copies the hang evidence to a new folder on the Desktop.
cd "$(dirname "$0")/../.." || exit 1
python3 -B tools/local_dev/copy_hang_reports.py
echo
read -r -p "Done. Press Return to close. "
