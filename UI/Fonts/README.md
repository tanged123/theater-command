# Fonts

Both are under the SIL Open Font License 1.1 (texts beside them).

- `Michroma-Regular.ttf`: titles and captions. Unchanged.
- `TheaterText.ttf`: body text. Saira Semi Condensed Medium with a tighter line height (1.14 em), so that
  it fits the windows' fixed rows. Renamed, because "Saira" is a reserved font name.

The mod loads both from `fonts.bundle`, made from these two files with `tools/make-font-bundle.py`. Run it
again after changing either one; the script says what it needs.
