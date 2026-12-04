import io

from PIL import Image


def thumbnail(rgba):
    """Render a gallery portrait on the same transparent canvas as the skin list."""
    small = rgba.copy()
    small.thumbnail((80, 80), Image.Resampling.LANCZOS)
    icon = Image.new("RGBA", (80, 80))
    icon.alpha_composite(small, ((80 - small.width) // 2, (80 - small.height) // 2))
    saved = io.BytesIO()
    icon.save(saved, format="PNG", compress_level=7)
    return saved.getvalue()
