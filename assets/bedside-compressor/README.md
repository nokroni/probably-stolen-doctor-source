# Fitted chest compressor

The fitted gantry and piston share a 104 × 48 RGBA atlas. The gantry occupies the top-left 80 × 44 cell. The piston occupies the top-right 22 × 32 cell at x = 82. Both draw at two source pixels per room unit. The piston contact center is 26 pixels below the top of its cell.

The fitted compressor was redrawn on the pixel grid from an original ImageGen concept made from a text prompt. The redraw uses hand-placed polygons and a fixed ward palette. Run `python assets/bedside-compressor/draw.py` with Pillow to rebuild the exact atlas.
