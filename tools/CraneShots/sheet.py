"""Puts the pictures of CraneShots beside each other: sheet.py <folder> [columns] [width]"""
import glob, os, sys
from PIL import Image
folder, columns, width = sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 2, int(sys.argv[3]) if len(sys.argv) > 3 else 960
files = sorted(glob.glob(os.path.join(folder, '[0-9][0-9]-*.png')))
high = width * 9 // 16
sheet = Image.new('RGB', (columns * width, -(-len(files) // columns) * high))
for i, name in enumerate(files): sheet.paste(Image.open(name).convert('RGB').resize((width, high), Image.LANCZOS), (i % columns * width, i // columns * high))
sheet.save(os.path.join(folder, 'sheet.jpg'), quality=90)
