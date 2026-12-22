"""Рисует иконку Converzion без внешних графических редакторов."""

from pathlib import Path

from PIL import Image, ImageDraw


ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "src" / "Converzion.App" / "Assets"


def lerp(a: tuple[int, int, int], b: tuple[int, int, int], t: float) -> tuple[int, int, int]:
    return tuple(round(a[i] + (b[i] - a[i]) * t) for i in range(3))


def main() -> None:
    ASSETS.mkdir(parents=True, exist_ok=True)
    size = 1024
    scale = 4
    w = size * scale
    canvas = Image.new("RGBA", (w, w), (0, 0, 0, 0))

    # Вертикальный градиент внутри скруглённого квадрата.
    gradient = Image.new("RGBA", (w, w), (0, 0, 0, 0))
    gpx = gradient.load()
    top = (255, 132, 92)
    bottom = (228, 75, 43)
    for y in range(w):
        color = lerp(top, bottom, y / (w - 1))
        for x in range(w):
            gpx[x, y] = (*color, 255)

    mask = Image.new("L", (w, w), 0)
    mask_draw = ImageDraw.Draw(mask)
    margin = 24 * scale
    radius = 220 * scale
    mask_draw.rounded_rectangle(
        (margin, margin, w - margin, w - margin),
        radius=radius,
        fill=255,
    )
    canvas.paste(gradient, (0, 0), mask)

    draw = ImageDraw.Draw(canvas)
    white = (255, 255, 255, 255)
    stroke = 74 * scale

    def s(x: float, y: float) -> tuple[int, int]:
        return round(x * w), round(y * w)

    # Верхняя стрелка: слева направо.
    y1 = 0.405
    draw.line([s(0.245, y1), s(0.735, y1)], fill=white, width=stroke)
    draw.ellipse(
        (
            round(0.245 * w - stroke / 2),
            round(y1 * w - stroke / 2),
            round(0.245 * w + stroke / 2),
            round(y1 * w + stroke / 2),
        ),
        fill=white,
    )
    draw.polygon(
        [s(0.625, 0.285), s(0.805, y1), s(0.625, 0.525), s(0.625, 0.455), s(0.725, y1), s(0.625, 0.355)],
        fill=white,
    )

    # Нижняя стрелка: справа налево.
    y2 = 0.625
    draw.line([s(0.755, y2), s(0.265, y2)], fill=white, width=stroke)
    draw.ellipse(
        (
            round(0.755 * w - stroke / 2),
            round(y2 * w - stroke / 2),
            round(0.755 * w + stroke / 2),
            round(y2 * w + stroke / 2),
        ),
        fill=white,
    )
    draw.polygon(
        [s(0.375, 0.505), s(0.195, y2), s(0.375, 0.745), s(0.375, 0.675), s(0.275, y2), s(0.375, 0.575)],
        fill=white,
    )

    final = canvas.resize((size, size), Image.Resampling.LANCZOS)
    final.save(ASSETS / "logo.png")
    final.save(
        ASSETS / "app.ico",
        format="ICO",
        sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)],
    )
    print(f"Иконка сохранена: {ASSETS / 'app.ico'}")


if __name__ == "__main__":
    main()
