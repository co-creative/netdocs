"""Makes the hyphenation patterns and their notice in Net.Code.Pdf.Templating/Rendering/Hyphenation.

Run from the repository root (standard library only, needs the internet):
    python tools/hyphenation/generate.py

The patterns are those of https://github.com/hyphenation/tex-hyphen at COMMIT, unchanged: one per line, then the
exceptions as '=ta-ble'. Lines that start with '%' are comments. The notice keeps each file's own header. Before moving
COMMIT, or adding a language, check the licence in the file's header.
"""
import os
import re
import urllib.request

COMMIT = "5684c0f51c0b81133db2efbe60a408b4155a3ff5"
LANGUAGES = ["de-1996", "en-gb", "en-us", "fr", "nl"]
SOURCE = "https://raw.githubusercontent.com/hyphenation/tex-hyphen/{}/hyph-utf8/tex/generic/hyph-utf8/patterns/tex/hyph-{}.tex"
OUT = os.path.join("Net.Code.Pdf.Templating", "Rendering", "Hyphenation")


def entries(tex, command):
    """The entries of every \\command{...} block, without comments."""
    code = re.sub(r"%.*", "", tex)
    return [entry for block in re.findall(r"\\" + command + r"\s*\{([^}]*)\}", code) for entry in block.split()]


def header(tex):
    """The leading comment lines: title, copyright, licence, authors."""
    lines = []
    for line in tex.splitlines():
        if not line.startswith("%") or re.match(r"%\s*=====", line):
            break
        lines.append(line[1:].removeprefix(" ").rstrip())
    return "\n".join(lines).strip()


def write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as file:
        file.write(text)


notice = [
    "The hyphenation patterns in Net.Code.Pdf.Templating (Rendering/Hyphenation/Patterns) come from the hyph-utf8\n"
    f"project, https://github.com/hyphenation/tex-hyphen, commit {COMMIT}.\n"
    "The pattern and exception lists are unchanged; only the TeX code and comments around them are removed. The header\n"
    "of each source file, with its copyright and licence, follows. The MIT licence that the Dutch file names has the\n"
    "same text as the one in the French file's header."
]
for language in LANGUAGES:
    with urllib.request.urlopen(SOURCE.format(COMMIT, language)) as response:
        tex = response.read().decode("utf-8")
    patterns = entries(tex, "patterns")
    exceptions = entries(tex, "hyphenation")
    copyright_line = re.search(r"^% (copyright: .*)$", tex, re.M).group(1)
    comment = f"% hyph-{language}, hyph-utf8 {COMMIT[:12]}; {copyright_line}\n% Licence: HYPHENATION-NOTICE.txt. Made by tools/hyphenation/generate.py.\n"
    write(os.path.join(OUT, "Patterns", f"{language}.txt"), comment + "\n".join(patterns + ["=" + word for word in exceptions]) + "\n")
    notice.append(f"---- hyph-{language}.tex ----\n\n{header(tex)}")
    print(f"{language}: {len(patterns)} patterns, {len(exceptions)} exceptions, longest {max(map(len, patterns))}")
write(os.path.join(OUT, "HYPHENATION-NOTICE.txt"), "\n\n".join(notice) + "\n")
