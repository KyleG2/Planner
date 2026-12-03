"""Regenerate the checked-in Android icons from the simple Planner clipboard design.
Optional development utility: requires Pillow. The server does not run this.
"""
from pathlib import Path
from PIL import Image, ImageDraw

output = Path(__file__).resolve().parents[1] / 'Planner App/wwwroot/icons'
scale = 3
image = Image.new('RGB', (512*scale, 512*scale), '#276653')
draw = ImageDraw.Draw(image)

def rect(bounds, radius, colour):
    draw.rounded_rectangle(tuple(n*scale for n in bounds), radius=radius*scale, fill=colour)

def line(points, colour, width):
    draw.line([(x*scale, y*scale) for x, y in points], fill=colour, width=width*scale, joint='curve')
    for x, y in (points[0], points[-1]):
        draw.ellipse(((x-width/2)*scale, (y-width/2)*scale, (x+width/2)*scale, (y+width/2)*scale), fill=colour)

rect((136,112,376,408),28,'#f4f8ee')
rect((200,96,312,144),16,'#bcd8c4')
for offset in (0,88):
    line([(174,221+offset),(192,239+offset),(226,199+offset)], '#276653',17)
    line([(254,222+offset),(328,222+offset)], '#709d88',16)
for size in (192,512):
    image.resize((size,size), Image.Resampling.LANCZOS).save(output / f'planner-{size}.png')
