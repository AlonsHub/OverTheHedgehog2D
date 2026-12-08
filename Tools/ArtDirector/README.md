# Art Director bridge

Lets Claude Code consult Codex as the project's Art Director and have it draw 2D assets. No API key: the tool runs
the Codex CLI (on the path, or the copy inside the Codex app) with the machine's own Codex login.

## One-time setup
1. Install the Codex app (or `npm i -g @openai/codex`) and log in with `codex login`.
2. Keep Tools/ArtDirector/STYLE_GUIDE.md current: Codex reads it on every request.
3. `--screen` keying needs Python with numpy, scipy and Pillow (the studio's `~/.studio/tools/chroma-key.py`).

## Commands
    node Tools/ArtDirector/artdirector.mjs direct "Give me a palette and shape language for the shop UI"
    node Tools/ArtDirector/artdirector.mjs direct "Review these screens" --images shot1.png,shot2.png --thread scratch/ui.thread
    node Tools/ArtDirector/artdirector.mjs image "<prompt>" --out Assets/Art/Generated/coin.png --screen green

- `direct` never changes files. `--images` attaches pictures; `--thread <file>` keeps one conversation going (the
  file holds Codex's session id; keep it out of the repo).
- `image --screen green|magenta` draws on a flat chroma screen and keys it to a transparent PNG. Use **magenta for
  anything that has green in it** (buttons, leaves, the hogs' garden props), green otherwise. Leave `--screen` off for
  opaque backgrounds. The generator never honours an exact size: trim and resample afterwards.
- One Codex run takes a few minutes; run it in the background.

## Keeping new sprites on-model (use --ref)
Plain text-to-image drifts into plush/clay/3D looks. Passing an existing sheet as a reference keeps the
outlines, shading and proportions consistent:

    node Tools/ArtDirector/artdirector.mjs image "<prompt: 'Redraw the attached sheet ... EXCEPT ...'>" \
      --out Assets/Art/Hogs/X/X_Idle.png --screen magenta --ref Assets/Art/SpriteSheets/Idle.png

Several refs are allowed (`--ref a.png,b.png`): pass the pose sheet first and the recolored character second,
and say "FIRST"/"SECOND" in the prompt.

## After generating
- `node Tools/ArtDirector/cleanalpha.mjs <png...>` strips the soft glow halo the model leaves on
  transparent backgrounds (keeps anti-aliased edges).
- `node Tools/ArtDirector/trimalpha.mjs <png...>` crops to the painted pixels. Do this for anything drawn in
  sliced/fitted mode (blocks, panels): the model never fills the canvas, and a transparent margin is what
  makes a sprite render smaller than its collider.
- `node Tools/ArtDirector/variant.mjs <in.png> <out.png> [--lighten 0.35] [--desat 0.2]` makes a lighter colour
  variant that keeps the outline and silhouette (the edits endpoint re-frames and washes out `--ref` recolours).
- `node Tools/ArtDirector/tile.mjs <in.png> <out.png> [--size 256] [--fill 0.5]` shrinks a sprite onto a square
  transparent canvas for textures that repeat along a LineRenderer (the aim dots): the margin is the gap.
- `node Tools/ArtDirector/defringe.mjs <png...> [--lum 0.42 --sat 0.6]` removes the OPAQUE pale rim / baked
  drop shadow the model paints around UI props (cleanalpha only handles semi-transparent halos): it floods
  from the canvas edge through light pixels and clears them, so anything inside the outline is safe.
- In Unity, `SpriteSheetImporter.ImportBands(path, ppu)` slices a sheet by detecting the frame rows/columns
  (grids come out slightly uneven); `ImportGrid` for scattered frames (particle bursts); `ImportSingle` for
  single sprites. `ContentBuilder` (menu *Over The Hedgehog > Build > Everything*) rebuilds clips, controllers,
  prefabs, VFX, block sets, levels and scenes from the imported art.
