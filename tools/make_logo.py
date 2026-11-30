from PIL import Image, ImageDraw, ImageFont
import os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "assets")
os.makedirs(ASSETS, exist_ok=True)

S = 1024
BG = (11, 13, 16, 255)
BORDER = (46, 50, 56, 255)
CAPSULE = (241, 241, 246, 255)
INK = (11, 13, 16, 255)
ACCENT = (91, 129, 204, 255)


def rounded(draw, box, radius, fill=None, outline=None, width=1):
    draw.rounded_rectangle(box, radius=radius, fill=fill, outline=outline, width=width)


img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# App-icon tile: a dark rounded square with a thin hairline.
rounded(d, [32, 32, 992, 992], 220, BG, BORDER, 7)

# The island itself: a clean white capsule.
rounded(d, [160, 410, 864, 614], 102, CAPSULE)

# Three waveform bars; the middle one carries the blue accent.
bars = [
    (340, 88, INK),
    (476, 160, ACCENT),
    (612, 112, INK),
]
for x, h, color in bars:
    y0 = 512 - h // 2
    rounded(d, [x, y0, x + 72, y0 + h], 30, color)

# PNG set.
img.save(os.path.join(ASSETS, "logo-1024.png"))
for size in [512, 256, 128, 64, 48, 32, 16]:
    img.resize((size, size), Image.LANCZOS).save(
        os.path.join(ASSETS, f"logo-{size}.png")
    )

# Windows app/tray icon, multi-size.
img.save(
    os.path.join(ASSETS, "app.ico"),
    format="ICO",
    sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)],
)

# Banner for GitHub / README.
W, H = 1280, 640
banner = Image.new("RGBA", (W, H), BG)
bd = ImageDraw.Draw(banner)

# Faint frame so the dark banner has an edge on light pages.
rounded(bd, [24, 24, W - 24, H - 24], 36, None, (42, 46, 53, 255), 2)

mark = img.resize((300, 300), Image.LANCZOS)
banner.alpha_composite(mark, (96, 170))

font_bold = None
font_regular = None
for path in [r"C:\Windows\Fonts\segoeuib.ttf", r"C:\Windows\Fonts\arialbd.ttf"]:
    if os.path.exists(path):
        font_bold = path
        break
for path in [r"C:\Windows\Fonts\segoeui.ttf", r"C:\Windows\Fonts\arial.ttf"]:
    if os.path.exists(path):
        font_regular = path
        break

title_font = ImageFont.truetype(font_bold, 78)
sub_font = ImageFont.truetype(font_regular, 30)
tag_font = ImageFont.truetype(font_regular, 22)

bd.text((456, 250), "Dynamic Player", font=title_font, fill=(255, 255, 255, 255), anchor="ls")
bd.text((456, 330), "Dynamic Island for Windows", font=sub_font, fill=(141, 140, 146, 255), anchor="ls")
bd.text((456, 390), "C#  ·  WinForms  ·  Portable", font=tag_font, fill=(91, 129, 204, 255), anchor="ls")

banner.save(os.path.join(ASSETS, "banner.png"))

# Matching vector mark.
svg = '''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1024 1024" role="img" aria-label="Dynamic Player">
  <rect x="32" y="32" width="960" height="960" rx="220" fill="#0B0D10" stroke="#2E3238" stroke-width="7"/>
  <rect x="160" y="410" width="704" height="204" rx="102" fill="#F1F1F6"/>
  <rect x="340" y="468" width="72" height="88" rx="30" fill="#0B0D10"/>
  <rect x="476" y="432" width="72" height="160" rx="30" fill="#5B81CC"/>
  <rect x="612" y="456" width="72" height="112" rx="30" fill="#0B0D10"/>
</svg>
'''
with open(os.path.join(ASSETS, "logo.svg"), "w", encoding="utf-8") as f:
    f.write(svg)

print("assets written:", sorted(os.listdir(ASSETS)))
