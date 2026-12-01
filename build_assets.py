from pathlib import Path
import csv
import json
import shutil
import zipfile

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
SOURCE_DIR = Path(__file__).resolve().parent
OUT = ROOT / 'deliverables'
SCALE = 3
W, H = 1600, 176
FONT_SIZE = 48
FONT_SOURCE = SOURCE_DIR / 'Fonts/NotoSans-Regular.ttf'
if not FONT_SOURCE.exists():
    FONT_SOURCE = Path('/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf')


def main():
    data = json.loads((SOURCE_DIR / 'lines.json').read_text(encoding='utf-8'))
    for sub in ['PNG_Strips', 'PNG_1920x1080', 'Text', 'Source/Fonts']:
        (OUT / sub).mkdir(parents=True, exist_ok=True)
    font_path = OUT / 'Source/Fonts/NotoSans-Regular.ttf'
    if not font_path.exists():
        shutil.copy2(FONT_SOURCE, font_path)
    font = ImageFont.truetype(str(font_path), FONT_SIZE * SCALE)
    alpha_report = []
    for row in data:
        assert row['en'] == ' '.join(row['lines'])
        assert 1 <= len(row['lines']) <= 2
        img = Image.new('RGBA', (W * SCALE, H * SCALE), (0, 0, 0, 0))
        d = ImageDraw.Draw(img)
        for index, line in enumerate(row['lines']):
            assert d.textlength(line, font=font) <= (W - 64) * SCALE, (row['id'], line)
            baseline = H - 44 - 62 * (len(row['lines']) - 1 - index)
            d.text((W * SCALE / 2, baseline * SCALE), line, font=font,
                   anchor='ms', fill=(248, 247, 241, 255),
                   stroke_width=4, stroke_fill=(27, 32, 30, 220))
        img = img.resize((W, H), Image.Resampling.LANCZOS)
        label = f"{row['id']:02d}_{row['kind']}"
        strip_path = OUT / 'PNG_Strips' / f'{label}.png'
        img.save(strip_path, optimize=True)
        frame = Image.new('RGBA', (1920, 1080), (0, 0, 0, 0))
        frame.alpha_composite(img, dest=(160, 836))
        frame.save(OUT / 'PNG_1920x1080' / f'{label}.png', optimize=True)
        alpha = img.getchannel('A')
        bbox = alpha.getbbox()
        assert alpha.getextrema() == (0, 255)
        assert bbox and 0 < bbox[0] < bbox[2] < W and 0 < bbox[1] < bbox[3] < H
        assert img.getpixel((0, 0)) == (0, 0, 0, 0)
        alpha_report.append({'id':row['id'], 'rgba':True, 'alpha_range':[0,255], 'text_bbox':bbox})
        row['sprite'] = 'PNG_Strips/' + label + '.png'
        row['fullscreen_sprite'] = 'PNG_1920x1080/' + label + '.png'
        row['subtitle'] = '\n'.join(row['lines'])

    public_data = {'project':'Surreal Clinic', 'language':'en', 'items':[
        {k:v for k,v in row.items() if k != 'zh'} for row in data
    ]}
    (OUT / 'Text/subtitles_en.json').write_text(json.dumps(public_data, ensure_ascii=False, indent=2), encoding='utf-8')
    with (OUT / 'Text/subtitles_en.csv').open('w', encoding='utf-8-sig', newline='') as f:
        writer = csv.DictWriter(f, fieldnames=['id','kind','text','subtitle','sprite','direction'])
        writer.writeheader()
        for row in data:
            writer.writerow({'id':f"{row['id']:02d}", 'kind':row['kind'], 'text':row['en'],
                             'subtitle':row['subtitle'], 'sprite':row['sprite'], 'direction':row.get('direction','')})
    english_script = '\n\n'.join(f"{r['id']:02d}. {r['en']}" for r in data)
    (OUT / 'Text/voiceover_en.txt').write_text(
        'SURREAL CLINIC — ENGLISH SCRIPT\n\n'
        '01–05, 07–08, 11–18: calm, reassuring voice with a subtle dreamlike distance.\n'
        '06: a soft monitor tone, then an even clinical system voice.\n'
        '09–10: on-screen control prompts; narration optional.\n'
        'Directions and numbers are not spoken and do not appear on the UI.\n\n' + english_script + '\n', encoding='utf-8')
    bilingual = '# Surreal Clinic 中英对照字幕\n\n' + '\n\n'.join(
        f"## {r['id']:02d}\n\n{r['zh']}\n\n{r['en']}" for r in data)
    bilingual += '\n\n第 6 条的仪器提示音为音效／配音制作标注，不显示在字幕图片中。\n'
    bilingual += '第 11 条将“侏儒”按缩放玩法译为“become very, very small”，使用自然的尺度描述。\n'
    bilingual += '第 18 条保留医患告别中“希望不再需要治疗”的含义，而非生硬的拒绝见面。\n'
    bilingual += '第 17 条书名与作者核对：https://www.johnstrelecky.com/books/cafe-on-the-edge-of-the-world/\n'
    (OUT / 'Text/translations_zh_en.md').write_text(bilingual, encoding='utf-8')
    readme = '''Surreal Clinic — Transparent English Subtitle UI

内容
PNG_Strips：18 张独立的 1600 × 176 RGBA 透明字幕。推荐用于 Unity UI Image。
PNG_1920x1080：同一批字幕的 1920 × 1080 透明全屏版本，便于过场叠加。
Text：英文配音稿、可编辑 JSON、CSV 和中英对照表。
Source：字体、许可证及生成脚本。

画面中只有英文字母和标点；无背景色、面板、编号、说话人标签或按键图标。
暖白色正文，48 px（1080p 参考分辨率），细炭黑描边沿字形轮廓分布。
长句已按语义拆为两行；每张图片仅包含一条台词／操作提示。

Unity 使用
1. 将 PNG_Strips 文件夹拖入 Assets，图片类型选择 Sprite (2D and UI)。
2. 启用 Alpha Is Transparency，保留 PNG 的 alpha 通道。
3. Canvas 使用 Screen Space - Overlay；Canvas Scaler 选择 Scale With Screen Size，参考分辨率设为 1920 × 1080。
4. 新建 UI Image，颜色保持白色且不透明；赋予对应字幕 Sprite，勾选 Preserve Aspect。
5. 将 Image 锚点和轴心设为下方居中，尺寸设为 1600 × 176，底部偏移为 68。
6. 根据对话触发或音频事件逐条替换 Sprite。对话结束后隐藏 Image。
7. 如果使用 PNG_1920x1080 全屏版本，将 Image 拉伸覆盖 Canvas；两种版本择一使用。

无需加载字体即可显示 PNG。需要修改内容时，可编辑 Text/subtitles_en.json，
或使用随附的 Source/lines.json 与 build_assets.py 重新生成（需 Python 与 Pillow）。

配音标注
第 6 条：先播放轻柔仪器提示音，再以平稳的仪器播报语气念出台词。
第 9、10 条：操作提示；可仅显示字幕。
其他台词：温和、克制，给停顿留出空间。
本包不设定时间轴，字幕切换应与最终配音及玩家进度对应。

英文书名采用 The Cafe on the Edge of the World，作者 John Strelecky。
'''
    (OUT / 'README.txt').write_text(readme, encoding='utf-8')
    for name in ['lines.json','build_assets.py']:
        shutil.copy2(SOURCE_DIR / name, OUT / 'Source' / name)
    for license_path in [Path('/usr/share/doc/fonts-noto-core/copyright'), Path('/usr/share/doc/fonts-noto/copyright')]:
        if license_path.exists():
            shutil.copy2(license_path, OUT / 'Source/Fonts/FONT_LICENSE.txt')
            break
    (ROOT / 'private').mkdir(exist_ok=True)
    (ROOT / 'private/validation.json').write_text(json.dumps(alpha_report, indent=2), encoding='utf-8')
    zip_path = ROOT / 'Surreal_Clinic_English_Subtitle_UI.zip'
    with zipfile.ZipFile(zip_path, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for p in sorted(OUT.rglob('*')):
            if p.is_file():
                z.write(p, Path('Surreal_Clinic_English_Subtitle_UI') / p.relative_to(OUT))
    with zipfile.ZipFile(zip_path) as z:
        assert z.testzip() is None
        assert len([n for n in z.namelist() if '/PNG_Strips/' in n]) == 18
        assert len([n for n in z.namelist() if '/PNG_1920x1080/' in n]) == 18
    print(json.dumps({'zip':str(zip_path), 'bytes':zip_path.stat().st_size,
                      'count':len(data), 'png_assets':36, 'alpha_validated':True}))


if __name__ == '__main__':
    main()
