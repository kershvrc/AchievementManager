from pathlib import Path
from PIL import Image


def hex_to_rgb(hex_color: str) -> tuple[int, int, int]:
    h = hex_color.strip().lstrip("#")
    if len(h) != 6:
        raise ValueError(f"Expected 6-digit hex color, got: {hex_color}")
    return tuple(int(h[i : i + 2], 16) for i in (0, 2, 4))


def remove_hex_color_from_folder(
    input_dir: str,
    output_dir: str,
    target_hex: str,
    tolerance: int = 0,
    recursive: bool = False,
    extensions: tuple[str, ...] = (".png", ".jpg", ".jpeg", ".bmp", ".webp"),
) -> None:
    src_root = Path(input_dir)
    dst_root = Path(output_dir)
    target_r, target_g, target_b = hex_to_rgb(target_hex)

    files = src_root.rglob("*") if recursive else src_root.iterdir()
    count = 0

    for path in files:
        if not path.is_file() or path.suffix.lower() not in extensions:
            continue

        rel = path.relative_to(src_root)
        out_path = (dst_root / rel).with_suffix(".png")
        out_path.parent.mkdir(parents=True, exist_ok=True)

        with Image.open(path) as img:
            rgba = img.convert("RGBA")
            pixels = rgba.getdata()
            new_pixels = []

            for r, g, b, a in pixels:
                if (
                    abs(r - target_r) <= tolerance
                    and abs(g - target_g) <= tolerance
                    and abs(b - target_b) <= tolerance
                ):
                    new_pixels.append((r, g, b, 0))
                else:
                    new_pixels.append((r, g, b, a))

            rgba.putdata(new_pixels)
            rgba.save(out_path, format="PNG")
            count += 1

    print(f"Processed {count} file(s) -> {dst_root}")


if __name__ == "__main__":
    remove_hex_color_from_folder(
        input_dir=r"",
        output_dir=r"\transparent_icons",
        target_hex="#808080",  # Replace with your exact background hex
        tolerance=0,          # Keep 0 for exact pixel art match; bump to 4-10 if slightly noisy
        recursive=False,
    )