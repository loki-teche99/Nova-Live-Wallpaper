"""
NOVA Live — Professional Microsoft Store App Icon & Asset Generator
Generates high-resolution Fluent-design icons with Aurora gradients,
ambient glow, and crisp geometric emblem.
"""

import math
from PIL import Image, ImageDraw, ImageFilter, ImageFont

def create_master_icon(size=1024):
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    # 1. Background rounded rectangle (squircle)
    margin = int(size * 0.06)
    radius = int(size * 0.22)
    bg_box = [margin, margin, size - margin, size - margin]

    # Create dark cosmic gradient background
    bg = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    bg_draw = ImageDraw.Draw(bg)

    # Draw gradient in squircle
    for y in range(margin, size - margin):
        factor = (y - margin) / float(size - 2 * margin)
        # Deep cosmic obsidian to midnight navy
        r = int(7 + 10 * factor)
        g = int(10 + 14 * factor)
        b = int(22 + 35 * factor)
        bg_draw.line([(margin, y), (size - margin, y)], fill=(r, g, b, 255))

    # Create mask for squircle
    mask = Image.new("L", (size, size), 0)
    mask_draw = ImageDraw.Draw(mask)
    mask_draw.rounded_rectangle(bg_box, radius=radius, fill=255)

    # Composite background
    img.paste(bg, (0, 0), mask)

    # 2. Add subtle inner glow & edge border
    border_layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    b_draw = ImageDraw.Draw(border_layer)
    b_draw.rounded_rectangle(bg_box, radius=radius, outline=(53, 214, 255, 70), width=int(size * 0.008))
    img = Image.alpha_composite(img, border_layer)

    # 3. Ambient Aurora Glow Behind the Emblem
    glow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    glow_draw = ImageDraw.Draw(glow)
    center_x, center_y = size // 2, size // 2

    # Cyan/Neon Blue radial glow
    for r in range(int(size * 0.35), 0, -4):
        alpha = int(35 * (1.0 - (r / (size * 0.35))))
        glow_draw.ellipse(
            [center_x - r - 40, center_y - r - 20, center_x + r - 40, center_y + r - 20],
            fill=(0, 242, 254, alpha)
        )
    # Magenta/Violet radial glow
    for r in range(int(size * 0.35), 0, -4):
        alpha = int(40 * (1.0 - (r / (size * 0.35))))
        glow_draw.ellipse(
            [center_x - r + 40, center_y - r + 30, center_x + r + 40, center_y + r + 30],
            fill=(255, 51, 102, alpha)
        )
    glow = glow.filter(ImageFilter.GaussianBlur(radius=25))
    img = Image.alpha_composite(img, glow)

    # 4. Draw the Hero Emblem: Dynamic 3D Aurora Prismatic Ribbon / Stylized 'N'
    # We will draw a dynamic folded ribbon representing live desktop waves & the letter 'N'
    emblem_layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    e_draw = ImageDraw.Draw(emblem_layer)

    cx = size * 0.5
    cy = size * 0.5
    w = size * 0.28
    h = size * 0.34

    # Coordinates for modern faceted 'N' with live wallpaper wave curves
    p1 = (cx - w, cy + h * 0.9)       # Left bottom
    p2 = (cx - w, cy - h * 0.9)       # Left top
    p3 = (cx - w * 0.38, cy - h * 0.9) # Left top inner
    p4 = (cx - w * 0.38, cy + h * 0.2) # Left mid
    
    p5 = (cx + w * 0.38, cy - h * 0.9) # Right top inner
    p6 = (cx + w, cy - h * 0.9)       # Right top
    p7 = (cx + w, cy + h * 0.9)       # Right bottom
    p8 = (cx + w * 0.38, cy + h * 0.9) # Right bottom inner
    p9 = (cx + w * 0.38, cy - h * 0.2) # Right mid

    # Left Vertical Stem (Cyan -> Electric Blue)
    left_stem = [p1, p2, p3, (cx - w * 0.38, cy + h * 0.9)]
    e_draw.polygon(left_stem, fill=(0, 242, 254, 250))

    # Diagonal Fold (Prismatic Aurora Gradient from Cyan through Violet to Magenta)
    # Draw interpolated quad slices for silky smooth gradient
    steps = 100
    for i in range(steps):
        t1 = i / float(steps)
        t2 = (i + 1) / float(steps)

        # Points along diagonal
        top_pt1 = (p2[0] + (p6[0] - p2[0]) * t1, p2[1] + (p7[1] - p2[1]) * t1)
        top_pt2 = (p2[0] + (p6[0] - p2[0]) * t2, p2[1] + (p7[1] - p2[1]) * t2)

        bot_pt1 = (p3[0] + (p7[0] - p3[0]) * t1, p4[1] + (p7[1] - p4[1]) * t1)
        bot_pt2 = (p3[0] + (p7[0] - p3[0]) * t2, p4[1] + (p7[1] - p4[1]) * t2)

        # Color interpolation: Cyan (0,242,254) -> Violet (138,43,226) -> Neon Magenta (255,51,102)
        if t1 < 0.5:
            st = t1 * 2.0
            r = int(0 + (138 - 0) * st)
            g = int(242 + (43 - 242) * st)
            b = int(254 + (226 - 254) * st)
        else:
            st = (t1 - 0.5) * 2.0
            r = int(138 + (255 - 138) * st)
            g = int(43 + (51 - 43) * st)
            b = int(226 + (102 - 226) * st)

        e_draw.polygon([top_pt1, top_pt2, bot_pt2, bot_pt1], fill=(r, g, b, 255))

    # Right Vertical Stem (Vibrant Magenta -> Warm Coral)
    right_stem = [(cx + w * 0.38, cy - h * 0.9), p6, p7, p8]
    e_draw.polygon(right_stem, fill=(255, 51, 102, 250))

    # 5. Overlaid Gloss & Crisp Highlights
    # Top edge highlight
    e_draw.line([p2, p6], fill=(255, 255, 255, 180), width=int(size * 0.005))
    e_draw.line([p1, p7], fill=(255, 255, 255, 90), width=int(size * 0.003))

    # Sparkling 4-point Starburst in top-right corner of the emblem
    star_cx = cx + w * 0.85
    star_cy = cy - h * 0.75
    star_size = size * 0.075

    star_pts = [
        (star_cx, star_cy - star_size),
        (star_cx + star_size * 0.22, star_cy - star_size * 0.22),
        (star_cx + star_size, star_cy),
        (star_cx + star_size * 0.22, star_cy + star_size * 0.22),
        (star_cx, star_cy + star_size),
        (star_cx - star_size * 0.22, star_cy + star_size * 0.22),
        (star_cx - star_size, star_cy),
        (star_cx - star_size * 0.22, star_cy - star_size * 0.22)
    ]
    e_draw.polygon(star_pts, fill=(255, 255, 255, 240))
    e_draw.ellipse(
        [star_cx - star_size * 0.15, star_cy - star_size * 0.15,
         star_cx + star_size * 0.15, star_cy + star_size * 0.15],
        fill=(255, 255, 255, 255)
    )

    # Star glow
    star_glow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    sg_draw = ImageDraw.Draw(star_glow)
    sg_draw.ellipse(
        [star_cx - star_size * 0.8, star_cy - star_size * 0.8,
         star_cx + star_size * 0.8, star_cy + star_size * 0.8],
        fill=(255, 255, 255, 120)
    )
    star_glow = star_glow.filter(ImageFilter.GaussianBlur(radius=10))

    # Composite emblem and star
    img = Image.alpha_composite(img, star_glow)
    img = Image.alpha_composite(img, emblem_layer)

    return img

def create_wide_logo(w=620, h=300):
    """Wide 310x150 tile (scale-200 is 620x300)"""
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    margin_x = int(w * 0.03)
    margin_y = int(h * 0.05)
    radius = int(h * 0.18)

    # Dark gradient background
    bg = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    bg_draw = ImageDraw.Draw(bg)
    for y in range(margin_y, h - margin_y):
        factor = (y - margin_y) / float(h - 2 * margin_y)
        r = int(7 + 10 * factor)
        g = int(10 + 14 * factor)
        b = int(22 + 35 * factor)
        bg_draw.line([(margin_x, y), (w - margin_x, y)], fill=(r, g, b, 255))

    mask = Image.new("L", (w, h), 0)
    m_draw = ImageDraw.Draw(mask)
    m_draw.rounded_rectangle([margin_x, margin_y, w - margin_x, h - margin_y], radius=radius, fill=255)
    img.paste(bg, (0, 0), mask)

    # Border
    border = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    b_draw = ImageDraw.Draw(border)
    b_draw.rounded_rectangle([margin_x, margin_y, w - margin_x, h - margin_y], radius=radius, outline=(53, 214, 255, 70), width=2)
    img = Image.alpha_composite(img, border)

    # Master emblem on left
    master = create_master_icon(size=512)
    emblem_size = int(h * 0.72)
    emblem_scaled = master.resize((emblem_size, emblem_size), Image.Resampling.LANCZOS)
    img.paste(emblem_scaled, (int(w * 0.08), int((h - emblem_size) / 2)), emblem_scaled)

    # Brand text: NOVA (bold) and LIVE WALLPAPERS (sub)
    text_x = int(w * 0.42)
    # Stylized lettering
    # "NOVA"
    try:
        font_large = ImageFont.truetype("segoeui.ttf", 68)
        font_bold = ImageFont.truetype("segoeuib.ttf", 68)
        font_sub = ImageFont.truetype("segoeuib.ttf", 20)
    except:
        font_bold = ImageFont.load_default()
        font_sub = ImageFont.load_default()

    draw.text((text_x, int(h * 0.28)), "NOVA", font=font_bold, fill=(255, 255, 255, 255))
    # Aurora accent line
    draw.line([(text_x, int(h * 0.62)), (text_x + 190, int(h * 0.62))], fill=(53, 214, 255, 220), width=3)
    draw.text((text_x, int(h * 0.67)), "LIVE WALLPAPERS", font=font_sub, fill=(53, 214, 255, 240))

    return img

def create_splash_screen(w=1240, h=600):
    """Splash Screen (1240x600 for scale-200)"""
    img = Image.new("RGBA", (w, h), (8, 11, 20, 255))
    draw = ImageDraw.Draw(img)

    # Centered Master Icon
    icon_size = 280
    master = create_master_icon(size=512)
    icon_scaled = master.resize((icon_size, icon_size), Image.Resampling.LANCZOS)
    img.paste(icon_scaled, ((w - icon_size) // 2, (h - icon_size) // 2 - 30), icon_scaled)

    # Subtle "NOVA" title below
    try:
        font_title = ImageFont.truetype("segoeuib.ttf", 36)
        font_sub = ImageFont.truetype("segoeui.ttf", 18)
    except:
        font_title = ImageFont.load_default()
        font_sub = ImageFont.load_default()

    tx = w // 2
    ty = (h + icon_size) // 2 - 10
    draw.text((tx, ty), "NOVA", font=font_title, fill=(255, 255, 255, 255), anchor="mt")
    draw.text((tx, ty + 42), "LIVE WALLPAPERS", font=font_sub, fill=(53, 214, 255, 200), anchor="mt")

    return img

if __name__ == "__main__":
    assets_dir = "src/managed/Nova.App/Assets"
    print(f"[*] Generating master 1024x1024 NOVA Aurora App Icon...")
    master = create_master_icon(1024)
    master.save(f"{assets_dir}/MasterIcon1024.png", "PNG")

    print("[*] Generating Microsoft Store and WinUI 3 Asset Suite...")

    # 1. StoreLogo.png (Standard 50x50, plus scale variants)
    master.resize((50, 50), Image.Resampling.LANCZOS).save(f"{assets_dir}/StoreLogo.png", "PNG")
    master.resize((100, 100), Image.Resampling.LANCZOS).save(f"{assets_dir}/StoreLogo.scale-200.png", "PNG")
    master.resize((200, 200), Image.Resampling.LANCZOS).save(f"{assets_dir}/StoreLogo.scale-400.png", "PNG")

    # 2. Square150x150Logo variants
    master.resize((150, 150), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square150x150Logo.png", "PNG")
    master.resize((300, 300), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square150x150Logo.scale-200.png", "PNG")
    master.resize((188, 188), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square150x150Logo.scale-125.png", "PNG")
    master.resize((225, 225), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square150x150Logo.scale-150.png", "PNG")
    master.resize((600, 600), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square150x150Logo.scale-400.png", "PNG")

    # 3. Square44x44Logo variants
    master.resize((44, 44), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.png", "PNG")
    master.resize((88, 88), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.scale-200.png", "PNG")
    master.resize((44, 44), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.scale-100.png", "PNG")
    master.resize((55, 55), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.scale-125.png", "PNG")
    master.resize((66, 66), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.scale-150.png", "PNG")
    master.resize((176, 176), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.scale-400.png", "PNG")

    # Targetsize taskbar & unplated icons
    master.resize((16, 16), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.targetsize-16.png", "PNG")
    master.resize((24, 24), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.targetsize-24.png", "PNG")
    master.resize((24, 24), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.targetsize-24_altform-unplated.png", "PNG")
    master.resize((32, 32), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.targetsize-32.png", "PNG")
    master.resize((48, 48), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.targetsize-48.png", "PNG")
    master.resize((48, 48), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.targetsize-48_altform-unplated.png", "PNG")
    master.resize((48, 48), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.targetsize-48_altform-lightunplated.png", "PNG")
    master.resize((256, 256), Image.Resampling.LANCZOS).save(f"{assets_dir}/Square44x44Logo.targetsize-256.png", "PNG")

    # 4. Wide310x150Logo
    wide_200 = create_wide_logo(620, 300)
    wide_200.save(f"{assets_dir}/Wide310x150Logo.scale-200.png", "PNG")
    wide_100 = wide_200.resize((310, 150), Image.Resampling.LANCZOS)
    wide_100.save(f"{assets_dir}/Wide310x150Logo.png", "PNG")
    wide_100.save(f"{assets_dir}/Wide310x150Logo.scale-100.png", "PNG")

    # 5. SplashScreen
    splash_200 = create_splash_screen(1240, 600)
    splash_200.save(f"{assets_dir}/SplashScreen.scale-200.png", "PNG")
    splash_100 = splash_200.resize((620, 300), Image.Resampling.LANCZOS)
    splash_100.save(f"{assets_dir}/SplashScreen.png", "PNG")
    splash_100.save(f"{assets_dir}/SplashScreen.scale-100.png", "PNG")

    # 6. LockScreenLogo (48x48 badge)
    master.resize((48, 48), Image.Resampling.LANCZOS).save(f"{assets_dir}/LockScreenLogo.scale-200.png", "PNG")
    master.resize((24, 24), Image.Resampling.LANCZOS).save(f"{assets_dir}/LockScreenLogo.png", "PNG")

    # 7. Multi-resolution Windows AppIcon.ico
    ico_sizes = [(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)]
    master.save(f"{assets_dir}/AppIcon.ico", format="ICO", sizes=ico_sizes)
    print("  -> Successfully generated all Store & WinUI visual assets + AppIcon.ico!")

