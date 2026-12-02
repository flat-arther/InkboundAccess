#!/usr/bin/env python3
"""Structural validation for InkboundAccess locale files (assets/locale/<lang>/ui.json)."""

import argparse
import json
import re
import sys
from pathlib import Path

VAR_RE = re.compile(r"\{(\w+)\}")
FORBIDDEN_PUNCT = ("\u2014", "\u2013", "\u201c", "\u201d", "\u2018", "\u2019")


def load_strict(path: Path) -> tuple[dict[str, str], list[str]]:
    errors: list[str] = []
    dups: list[str] = []

    def check_pairs(pairs: list[tuple[str, object]]) -> dict[str, object]:
        out: dict[str, object] = {}
        for k, v in pairs:
            if k in out:
                dups.append(k)
            out[k] = v
        return out

    try:
        data = json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=check_pairs)
    except Exception as exc:
        return {}, [f"{path}: invalid JSON: {exc}"]

    if not isinstance(data, dict):
        return {}, [f"{path}: root must be a JSON object"]

    for k in dups:
        errors.append(f"{path}: duplicate key '{k}'")

    clean: dict[str, str] = {}
    for k, v in data.items():
        if not isinstance(v, str):
            errors.append(f"{path}: {k}: value must be a string, got {type(v).__name__}")
        else:
            clean[k] = v
    return clean, errors


def validate_locale(en: dict[str, str], target_path: Path, allow_partial: bool = False) -> list[str]:
    target, errors = load_strict(target_path)
    if not target and errors:
        return errors

    name = target_path.parent.name
    for k in target:
        if k not in en:
            errors.append(f"{name}: {k}: unknown key (not in en-US)")

    if not allow_partial:
        for k in en:
            if k not in target:
                errors.append(f"{name}: {k}: missing key")

    for k, val in target.items():
        if k not in en:
            continue
        en_val = en[k]
        if en_val.strip() != "" and val.strip() == "":
            errors.append(f"{name}: {k}: empty value")
        en_vars = sorted(VAR_RE.findall(en_val))
        tg_vars = sorted(VAR_RE.findall(val))
        if en_vars != tg_vars:
            errors.append(f"{name}: {k}: placeholder mismatch: expected {en_vars}, got {tg_vars}")
        for ch in FORBIDDEN_PUNCT:
            if ch in val and ch not in en_val:
                errors.append(f"{name}: {k}: contains forbidden typographic punctuation {repr(ch)}")

    return errors


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("locales", nargs="*", help="Locale codes to validate (default: all non-en-US)")
    parser.add_argument("--partial", action="store_true", help="Allow missing keys (for in-progress drafts)")
    args = parser.parse_args()

    repo = Path(__file__).resolve().parent.parent
    locale_root = repo / "assets" / "locale"
    en_path = locale_root / "en-US" / "ui.json"
    en, en_errors = load_strict(en_path)
    if en_errors:
        print("\n".join(en_errors), file=sys.stderr)
        return 1

    if args.locales:
        targets = [locale_root / loc / "ui.json" for loc in args.locales if loc != "en-US"]
    else:
        targets = sorted(p for p in locale_root.glob("*/ui.json") if p.parent.name != "en-US")

    all_errors: list[str] = []
    for t in targets:
        if not t.exists():
            all_errors.append(f"Missing file: {t}")
            continue
        errs = validate_locale(en, t, allow_partial=args.partial)
        all_errors.extend(errs)
        if not errs:
            tg, _ = load_strict(t)
            print(f"OK: {t.parent.name} ({len(tg)}/{len(en)} keys)")

    if all_errors:
        print("\n".join(all_errors[:100]), file=sys.stderr)
        if len(all_errors) > 100:
            print(f"... and {len(all_errors) - 100} more errors", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
