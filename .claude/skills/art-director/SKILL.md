---
name: art-director
description: Consult Codex as the project's Art Director for art direction, or have it draw 2D sprite/UI assets. Use when the user asks for art direction, a new sprite/icon/background, or to "ask the art director".
---

# Art Director (Codex)

Script: `Tools/ArtDirector/artdirector.mjs` (Node). It runs the machine's Codex CLI with its own login, no API key.
If Codex is missing, tell the user to follow `Tools/ArtDirector/README.md`. A run takes minutes: run it in the background.

## Workflow for a new asset
1. Ask for direction first (attach screenshots or existing sprites when the AD has to judge a look):
   `node Tools/ArtDirector/artdirector.mjs direct "Write an image prompt for: <asset description>. Match the style guide." [--images a.png] [--thread <file>]`
2. Draw with the returned prompt:
   `node Tools/ArtDirector/artdirector.mjs image "<prompt>" --out Assets/Art/Generated/<name>.png --screen magenta|green`
   `--screen` gives a transparent sprite (magenta for anything with green in it); omit it for backgrounds.
3. Trim/defringe as the README says, run `assets-refresh`, then set the texture importer (Sprite 2D, PPU, filter mode) to match existing sprites in Assets/Art.
4. Show the user the result (Read the PNG) before wiring it into a prefab/scene.

## Pure direction (no image)
`node Tools/ArtDirector/artdirector.mjs direct "<question>" [--images ...] [--thread <file>]`: palette, composition, feedback on screenshots, scope.

Keep the style guide at `Tools/ArtDirector/STYLE_GUIDE.md` updated when the user makes style decisions.
