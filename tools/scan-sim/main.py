"""Track & Trace device scan simulator.

Posts scan events to the SERP scan API using a device API key and idempotency keys.
Supports duplicate-scan injection (409 TRACE_DUPLICATE_SCAN) and out-of-sequence
injection (422 TRACE_OUT_OF_SEQUENCE) for resilience demos.

Examples:
  python main.py --idle
  python main.py --serials DV-2026-000001,DV-2026-000002 --stage RECEIVING --scan-type out --count 2
  python main.py --serials DV-2026-000001 --stage KITTING --scan-type out --inject-duplicate
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import time
import urllib.error
import urllib.request
import uuid


DEFAULT_API_URL = "http://api:8080"
DEFAULT_API_KEY = "serp-demo-device-key-2026"
SCAN_PATH = "/api/v1/trace/scans"


def post_scan(base_url: str, api_key: str, payload: dict, idempotency_key: str) -> tuple[int, dict]:
    url = base_url.rstrip("/") + SCAN_PATH
    data = json.dumps(payload).encode("utf-8")
    request = urllib.request.Request(url, data=data, method="POST")
    request.add_header("Content-Type", "application/json")
    request.add_header("X-Api-Key", api_key)
    request.add_header("Idempotency-Key", idempotency_key)
    try:
        with urllib.request.urlopen(request, timeout=15) as response:
            body = response.read().decode("utf-8")
            return response.status, json.loads(body) if body else {}
    except urllib.error.HTTPError as error:
        body = error.read().decode("utf-8")
        try:
            parsed = json.loads(body) if body else {}
        except json.JSONDecodeError:
            parsed = {"raw": body}
        return error.code, parsed
    except urllib.error.URLError as error:
        return 0, {"error": str(error.reason)}


def build_payload(args: argparse.Namespace, serial: str, stage: str, scan_type: str) -> dict:
    payload: dict = {
        "serial": serial,
        "stageCode": stage,
        "scanType": scan_type,
        "deviceId": args.device_id,
    }
    if args.child_serials:
        payload["childSerials"] = [item.strip().upper() for item in args.child_serials.split(",") if item.strip()]
    return payload


def main() -> int:
    parser = argparse.ArgumentParser(description="SERP Track & Trace scan simulator")
    parser.add_argument("--idle", action="store_true", help="Keep the container alive without sending scans")
    parser.add_argument("--serials", default="", help="Comma-separated unit serials to scan")
    parser.add_argument("--stage", default="RECEIVING", help="Stage code for the scan")
    parser.add_argument("--scan-type", default="out", choices=["in", "out", "consume", "qc", "pack", "unpack"])
    parser.add_argument("--child-serials", default="", help="Comma-separated child serials for pack scans")
    parser.add_argument("--count", type=int, default=1, help="Number of passes over the serial list")
    parser.add_argument("--interval", type=float, default=1.0, help="Seconds between scans")
    parser.add_argument("--device-id", default="scan-sim", help="Device identifier recorded on scan events")
    parser.add_argument("--inject-duplicate", action="store_true", help="Replay the first scan with a new idempotency key")
    parser.add_argument("--inject-out-of-sequence", action="store_true", help="Send a deliberate out-of-sequence scan")
    args = parser.parse_args()

    if args.idle or not args.serials.strip():
        print("scan-sim idle: pass --serials to post scans", flush=True)
        while True:
            time.sleep(3600)

    base_url = os.environ.get("TRACE_API_URL", DEFAULT_API_URL)
    api_key = os.environ.get("SCAN_SIM_API_KEY", DEFAULT_API_KEY)
    serials = [item.strip().upper() for item in args.serials.split(",") if item.strip()]
    unexpected_failures = 0

    if args.inject_out_of_sequence:
        serial = serials[0]
        payload = build_payload(args, serial, "HANDOVER", "in")
        status, body = post_scan(base_url, api_key, payload, f"sim-oos-{uuid.uuid4().hex}")
        code = body.get("code", "")
        expected = status == 422 and code == "TRACE_OUT_OF_SEQUENCE"
        print(f"out-of-sequence injection {serial}: HTTP {status} {code} {'(expected)' if expected else '(unexpected)'}", flush=True)
        if not expected:
            unexpected_failures += 1

    first_payload: dict | None = None
    for _ in range(max(1, args.count)):
        for serial in serials:
            payload = build_payload(args, serial, args.stage, args.scan_type)
            status, body = post_scan(base_url, api_key, payload, f"sim-{uuid.uuid4().hex}")
            if status == 200:
                if first_payload is None:
                    first_payload = payload
                print(
                    f"scan {serial} {args.scan_type}@{args.stage}: HTTP 200 event={body.get('eventId')} "
                    f"next={body.get('nextStageCode')} status={body.get('unitStatus')}",
                    flush=True,
                )
            else:
                unexpected_failures += 1
                print(f"scan {serial} {args.scan_type}@{args.stage}: HTTP {status} {body.get('code')} {body.get('detail', '')}", flush=True)
            if args.interval > 0:
                time.sleep(args.interval)

    if args.inject_duplicate and first_payload is not None:
        status, body = post_scan(base_url, api_key, first_payload, f"sim-dup-{uuid.uuid4().hex}")
        code = body.get("code", "")
        expected = status == 409 and code == "TRACE_DUPLICATE_SCAN"
        print(
            f"duplicate injection {first_payload['serial']}: HTTP {status} {code} originalEventId={body.get('originalEventId')} "
            f"{'(expected)' if expected else '(unexpected)'}",
            flush=True,
        )
        if not expected:
            unexpected_failures += 1

    return 1 if unexpected_failures else 0


if __name__ == "__main__":
    sys.exit(main())
