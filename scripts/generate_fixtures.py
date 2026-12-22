"""Генерирует тестовые изображения. Для HEIC нужен пакет pillow-heif."""

from pathlib import Path

from PIL import Image, ImageCms, ImageDraw


ROOT = Path(__file__).resolve().parent.parent
FIXTURES = ROOT / "tests" / "Converzion.Core.Tests" / "Fixtures"
SAMPLES = ROOT / "samples"


def save_simple(path: Path) -> None:
    image = Image.new("RGB", (640, 480), (238, 116, 72))
    draw = ImageDraw.Draw(image)
    draw.rounded_rectangle((70, 60, 570, 420), radius=48, fill=(255, 255, 255))
    draw.ellipse((220, 140, 420, 340), fill=(238, 116, 72))
    image.save(path, "WEBP", quality=90)


def save_transparent(path: Path) -> None:
    image = Image.new("RGBA", (320, 240), (0, 0, 0, 0))
    ImageDraw.Draw(image).ellipse((40, 30, 280, 210), fill=(20, 120, 230, 170))
    image.save(path, "WEBP", lossless=True)


def save_oriented(path: Path) -> None:
    # Левая половина красная, правая синяя; зелёный маркер — в левом верхнем углу.
    # EXIF Orientation=6 означает, что для просмотра изображение нужно повернуть
    # на 90° по часовой стрелке: 120x80 превращается в 80x120, а маркер
    # переезжает в правый верхний угол.
    image = Image.new("RGB", (120, 80), (220, 60, 60))
    draw = ImageDraw.Draw(image)
    draw.rectangle((0, 0, 59, 79), fill=(230, 70, 60))
    draw.rectangle((60, 0, 119, 79), fill=(40, 110, 220))
    draw.rectangle((0, 0, 19, 19), fill=(30, 180, 80))

    exif = Image.Exif()
    exif[0x010F] = "Converzion Test Camera"
    exif[0x0110] = "FixtureModel"
    exif[0x0131] = "Converzion fixture generator"
    exif[0x013B] = "Test Author"
    exif[0x0112] = 6
    image.save(path, "WEBP", quality=95, method=4, exif=exif.tobytes())


def save_with_icc(path: Path) -> None:
    image = Image.new("RGB", (96, 64), (56, 132, 210))
    icc = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()
    image.save(path, "WEBP", lossless=True, icc_profile=icc)


def save_heic(path: Path) -> bool:
    try:
        import pillow_heif
    except ImportError:
        print("pillow-heif не установлен — существующий HEIC-файл не изменён.")
        return False

    pillow_heif.register_heif_opener()
    width, height = 960, 640
    image = Image.new("RGB", (width, height))
    pixels = image.load()
    for y in range(height):
        vertical = 1 - y / height
        for x in range(width):
            pixels[x, y] = (
                int(25 + 110 * vertical**1.4 + 40 * x / width),
                int(95 + 120 * vertical + 20 * x / width),
                int(170 + 70 * vertical),
            )

    draw = ImageDraw.Draw(image)
    draw.ellipse((650, 80, 790, 220), fill=(255, 215, 140))
    draw.polygon(
        [(0, 470), (170, 300), (310, 420), (470, 250), (670, 460), (820, 335), (960, 450), (960, 640), (0, 640)],
        fill=(42, 78, 112),
    )
    draw.polygon(
        [(210, 405), (470, 250), (720, 430), (560, 390), (470, 430), (360, 382), (260, 435)],
        fill=(232, 239, 246),
    )
    draw.polygon(
        [(0, 520), (230, 420), (460, 530), (710, 430), (960, 525), (960, 640), (0, 640)],
        fill=(31, 112, 108),
    )
    draw.polygon(
        [(0, 585), (250, 515), (520, 600), (760, 520), (960, 590), (960, 640), (0, 640)],
        fill=(24, 80, 88),
    )
    image.save(path, "HEIF", quality=88)
    return True


def main() -> None:
    for folder in (FIXTURES, SAMPLES, SAMPLES / "webp", SAMPLES / "heic"):
        folder.mkdir(parents=True, exist_ok=True)

    save_simple(FIXTURES / "simple.webp")
    save_transparent(FIXTURES / "transparent.webp")
    save_oriented(FIXTURES / "oriented.webp")
    save_with_icc(FIXTURES / "with-icc.webp")
    (FIXTURES / "not-image.webp").write_text("Это не изображение, а обычный текст.", encoding="utf-8")

    # Копии для демонстрационного запуска.
    for name in ("simple.webp", "transparent.webp"):
        (SAMPLES / "webp" / name).write_bytes((FIXTURES / name).read_bytes())
    (SAMPLES / "webp" / "oriented.webp").write_bytes((FIXTURES / "oriented.webp").read_bytes())
    if save_heic(FIXTURES / "photo.heic"):
        (SAMPLES / "heic" / "photo.heic").write_bytes((FIXTURES / "photo.heic").read_bytes())

    print(f"Fixtures written to {FIXTURES}")


if __name__ == "__main__":
    main()
