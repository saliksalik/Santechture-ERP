"""Placeholder for the Track & Trace device simulator (real simulator arrives in Phase 4)."""

import sys
import time

if "--idle" in sys.argv:
    print("scan-sim placeholder: real simulator arrives in Phase 4", flush=True)
    while True:
        time.sleep(3600)
