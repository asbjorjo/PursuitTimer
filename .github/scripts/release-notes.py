"""Turns GitHub Release notes into plain store release notes.

Reads Markdown on stdin and writes two files: notes-en.txt and notes-no.txt.
A heading named "Norsk" (any level) starts the Norwegian part; without one,
both files get the same text. Markdown that stores show literally is removed:
headings, the "Full Changelog" line, and "by @user in <url>" credits.
"""
import re
import sys

def clean(text: str) -> str:
    lines = []
    for line in text.splitlines():
        stripped = line.strip()
        if stripped.startswith("**Full Changelog**"):
            continue
        if re.match(r"^#+\s", stripped):
            continue
        line = re.sub(r"\s+by @[\w-]+ in https?://\S+", "", line)
        line = re.sub(r"\s+in https?://github\.com/\S+/pull/\d+", "", line)
        line = re.sub(r"^\s*[*-]\s+", "• ", line)
        line = re.sub(r"\*\*(.+?)\*\*", r"\1", line)
        line = re.sub(r"\[(.+?)\]\(.+?\)", r"\1", line)
        lines.append(line.rstrip())
    return re.sub(r"\n{3,}", "\n\n", "\n".join(lines)).strip()

body = sys.stdin.read().replace("\r\n", "\n")
parts = re.split(r"^#+\s*Norsk\s*$", body, maxsplit=1, flags=re.MULTILINE | re.IGNORECASE)
english = clean(parts[0])
norwegian = clean(parts[1]) if len(parts) > 1 else english

with open("notes-en.txt", "w", encoding="utf-8") as f:
    f.write(english)
with open("notes-no.txt", "w", encoding="utf-8") as f:
    f.write(norwegian or english)
