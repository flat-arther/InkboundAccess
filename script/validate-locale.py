#!/usr/bin/env python3
"""Structural validation for InkboundAccess locale files (assets/locale/<lang>/*.json)."""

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


def load_locale_dir(lang_dir: Path) -> tuple[dict[str, dict[str, str]], list[str]]:
    files: dict[str, dict[str, str]] = {}
    errors: list[str] = []
    seen_keys: dict[str, str] = {}

    for path in sorted(lang_dir.glob("*.json")):
        data, errs = load_strict(path)
        errors.extend(errs)
        for k in data:
            if k in seen_keys:
                errors.append(f"{lang_dir.name}/{path.name}: duplicate key '{k}' (already in {seen_keys[k]})")
            else:
                seen_keys[k] = path.name
        files[path.name] = data

    return files, errors


def validate_locale(
    en_files: dict[str, dict[str, str]],
    target_dir: Path,
    allow_partial: bool = False,
) -> tuple[int, list[str]]:
    tg_files, errors = load_locale_dir(target_dir)
    name = target_dir.name
    total_keys = sum(len(v) for v in tg_files.values())

    for fname in tg_files:
        if fname not in en_files:
            errors.append(f"{name}/{fname}: unexpected file (not in en-US)")

    for fname, en_map in en_files.items():
        if fname not in tg_files:
            if not allow_partial:
                errors.append(f"{name}/{fname}: missing file")
            continue
        tg_map = tg_files[fname]
        for k in tg_map:
            if k not in en_map:
                errors.append(f"{name}/{fname}: {k}: unknown key (not in en-US/{fname})")
        if not allow_partial:
            for k in en_map:
                if k not in tg_map:
                    errors.append(f"{name}/{fname}: {k}: missing key")
        for k, val in tg_map.items():
            if k not in en_map:
                continue
            en_val = en_map[k]
            if en_val.strip() != "" and val.strip() == "":
                errors.append(f"{name}/{fname}: {k}: empty value")
            en_vars = sorted(VAR_RE.findall(en_val))
            tg_vars = sorted(VAR_RE.findall(val))
            if en_vars != tg_vars:
                errors.append(f"{name}/{fname}: {k}: placeholder mismatch: expected {en_vars}, got {tg_vars}")
            for ch in FORBIDDEN_PUNCT:
                if ch in val and ch not in en_val:
                    errors.append(f"{name}/{fname}: {k}: contains forbidden typographic punctuation {repr(ch)}")

    return total_keys, errors


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("locales", nargs="*", help="Locale codes to validate (default: all non-en-US)")
    parser.add_argument("--partial", action="store_true", help="Allow missing keys/files (for in-progress drafts)")
    args = parser.parse_args()

    repo = Path(__file__).resolve().parent.parent
    locale_root = repo / "assets" / "locale"
    en_files, en_errors = load_locale_dir(locale_root / "en-US")
    if en_errors:
        print("\n".join(en_errors), file=sys.stderr)
        return 1
    en_total = sum(len(v) for v in en_files.values())

    if args.locales:
        targets = [locale_root / loc for loc in args.locales if loc != "en-US"]
    else:
        targets = sorted(p for p in locale_root.iterdir() if p.is_dir() and p.name != "en-US")

    all_errors: list[str] = []
    for t in targets:
        if not t.exists():
            all_errors.append(f"Missing locale directory: {t}")
            continue
        count, errs = validate_locale(en_files, t, allow_partial=args.partial)
        all_errors.extend(errs)
        if not errs:
            print(f"OK: {t.name} ({count}/{en_total} keys across {len(en_files)} files)")

    if all_errors:
        print("\n".join(all_errors[:100]), file=sys.stderr)
        if len(all_errors) > 100:
            print(f"... and {len(all_errors) - 100} more errors", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
