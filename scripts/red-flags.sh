#!/usr/bin/env bash
# Flags risky patterns in lines ADDED since the base branch.
# A flagged line passes only if it carries "// REVIEWED: <reason>" on the same line.
#
# Usage: scripts/red-flags.sh [base-ref]     (default: origin/main)

set -euo pipefail

BASE="${1:-origin/main}"

# Patterns that commonly indicate a weakened safeguard or a known AI-code failure mode.
# In .cshtml files, inline JavaScript is also flagged: <script> without src (JSON data blocks allowed),
# on*= handler attributes and hx-on attributes (CLAUDE.md section 5).
export RED_FLAG_PATTERN='IgnoreQueryFilters|AllowAnonymous|IgnoreAntiforgeryToken|FromSqlRaw|ExecuteSqlRaw|SqlQueryRaw|#pragma warning disable|SuppressMessage|DisableRequestSizeLimit|Html\.Raw|\.Result([^A-Za-z0-9_]|$)|\.Wait\(\)|Skip *=|catch *\( *Exception[^)]*\) *\{ *\}|TrustServerCertificate *= *true|ServerCertificateCustomValidationCallback|DangerousAcceptAnyServerCertificateValidator'

if ! git rev-parse --verify --quiet "$BASE" >/dev/null; then
  echo "red-flags: base ref '$BASE' not found (fetch it or pass another ref)" >&2
  exit 2
fi

if git diff -U0 "$BASE"...HEAD -- '*.cs' '*.cshtml' '*.razor' | awk '
  BEGIN { pat = ENVIRON["RED_FLAG_PATTERN"]; found = 0 }
  /^\+\+\+ / { file = substr($0, 7); next }
  /^@@/ {
    match($0, /\+[0-9]+/)
    line = substr($0, RSTART + 1, RLENGTH - 1) - 1
    next
  }
  /^\+/ {
    line++
    text = substr($0, 2)
    razor_js = (file ~ /\.cshtml$/) && ((text ~ /<script/ && text !~ /src=/ && text !~ /application\/json/) || text ~ /[ \t]on[a-z]+[ \t]*=/ || text ~ /hx-on/)
    if ((text ~ pat || razor_js) && text !~ /REVIEWED:/) {
      printf "%s:%d: %s\n", file, line, text
      found = 1
    }
    next
  }
  END { exit found }
'; then
  echo "red-flags: no unreviewed red-flag patterns in changes since $BASE"
else
  echo
  echo "red-flags: the lines above match risky patterns."
  echo "Fix them, or add '// REVIEWED: <reason>' on the same line and justify it in the PR."
  exit 1
fi
