"""Put the windows from build/pictures together into docs/media."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

HERE = Path(__file__).parent.parent
TAKEN, MEDIA = HERE / "build/pictures", HERE / "docs/media"
MEDIA.mkdir(parents=True, exist_ok=True)


def taken(name): return Image.open(TAKEN / f"{name}.png").convert("RGBA")


def shadow(canvas, shape, at, blur, strength):
    dark = Image.new("RGBA", canvas.size)
    dark.paste((0, 0, 0, strength), (at[0], at[1] + blur // 2), shape.getchannel("A"))
    canvas.alpha_composite(dark.filter(ImageFilter.GaussianBlur(blur)))


def phone(look, height):
    screen = taken(f"phone-{look}")
    screen = screen.resize((round(screen.width * height / screen.height), height), Image.LANCZOS)
    edge, corner = round(height * .012), round(height * .036)
    size = (screen.width + 2 * edge, height + 2 * edge)
    big = Image.new("L", (size[0] * 3, size[1] * 3))
    ImageDraw.Draw(big).rounded_rectangle((0, 0, big.width - 1, big.height - 1), (corner + edge) * 3, 255)
    body = Image.new("RGBA", size, "#3a3633")
    body.putalpha(big.resize(size, Image.LANCZOS))
    glass = Image.new("L", (screen.width * 3, height * 3))
    ImageDraw.Draw(glass).rounded_rectangle((0, 0, glass.width - 1, glass.height - 1), corner * 3, 255)
    body.paste(screen, (edge, edge), glass.resize(screen.size, Image.LANCZOS))
    return body


def keep(picture, name, width):
    picture.resize((width, round(picture.height * width / picture.width)), Image.LANCZOS).save(MEDIA / f"{name}.webp", quality=88, method=6)


for look in ("dark", "light"):
    window, front = taken(f"watch-{look}"), phone(look, 1130)
    hero = Image.new("RGBA", (window.width + 230, window.height + 130))
    shadow(hero, window, (60, 30), 36, 110)
    hero.alpha_composite(window, (60, 30))
    spot = (hero.width - front.width - 50, hero.height - front.height - 50)
    shadow(hero, front, spot, 30, 150)
    hero.alpha_composite(front, spot)
    keep(hero, f"hero-{look}", 1800)

    keep(taken(f"library-{look}"), f"library-{look}", 1400)
    page, sheet = taken(f"youtube-{look}"), taken(f"save-sheet-{look}")
    keep(page, f"youtube-{look}", 1400)
    dim = Image.new("RGBA", page.size, (0, 0, 0, 90))
    dim.putalpha(page.getchannel("A").point(lambda a: a * 90 // 255))
    page.alpha_composite(dim)
    spot = ((page.width - sheet.width) // 2, (page.height - sheet.height) // 2)
    shadow(page, sheet, spot, 40, 120)
    page.alpha_composite(sheet, spot)
    keep(page, f"save-{look}", 1400)
keep(taken("listen-dark"), "listen", 1400)
