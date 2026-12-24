"""Makes the pictures of the emojis for the app and for the page of phones.

    python tools/emoji/make.py        after a change of the list below, of Pokes.All or of draw.py

Most are Microsoft's Fluent Emoji, https://github.com/microsoft/fluentui-emoji, under the MIT license, whose notice is beside them in LICENSE.txt. What
isn't among them comes from draw.py. A new emoji of Reaction.All needs a line here. EmojiArtTests finds those that are missing. Needs numpy and Pillow."""
import io, os, tempfile, urllib.parse, urllib.request
from concurrent.futures import ThreadPoolExecutor
from PIL import Image
import draw

FROM = 'https://raw.githubusercontent.com/microsoft/fluentui-emoji/1ffb34c752ecf5d402f04cfb4b392c77f57c54bc/'
HERE = os.path.dirname(os.path.abspath(__file__))
APP, PHONE = (os.path.join(HERE, '..', '..', 'src', p) for p in ('VibeCast.Sdk/emoji', 'VibeCast.Server/phone/emoji'))
SKIN = {'Clapping hands', 'Thumbs up', 'Thumbs down', 'Folded hands', 'Sign of the horns', 'Woman dancing', 'Person facepalming', 'Raised hand'}
FLUENT = {
    '❤': 'Red heart',
    '😂': 'Face with tears of joy',
    '👍': 'Thumbs up',
    '😮': 'Face with open mouth',
    '🔥': 'Fire',
    '👏': 'Clapping hands',
    '😢': 'Crying face',
    '🎉': 'Party popper',
    '🤣': 'Rolling on the floor laughing',
    '😍': 'Smiling face with heart-eyes',
    '🤯': 'Exploding head',
    '💀': 'Skull',
    '😱': 'Face screaming in fear',
    '🤔': 'Thinking face',
    '😴': 'Sleeping face',
    '😎': 'Smiling face with sunglasses',
    '🥱': 'Yawning face',
    '😡': 'Pouting face',
    '🤮': 'Face vomiting',
    '🙄': 'Face with rolling eyes',
    '🥳': 'Partying face',
    '🤩': 'Star-struck',
    '😭': 'Loudly crying face',
    '🫡': 'Saluting face',
    '🍿': 'Popcorn',
    '👀': 'Eyes',
    '🙈': 'See-no-evil monkey',
    '💩': 'Pile of poo',
    '👎': 'Thumbs down',
    '🤡': 'Clown face',
    '👻': 'Ghost',
    '🤦': 'Person facepalming',
    '💯': 'Hundred points',
    '⭐': 'Star',
    '🤘': 'Sign of the horns',
    '🙏': 'Folded hands',
    '🦆': 'Duck',
    '🐔': 'Chicken',
    '🍕': 'Pizza',
    '🍺': 'Beer mug',
    '🚀': 'Rocket',
    '🌈': 'Rainbow',
    '💸': 'Money with wings',
    '🎸': 'Guitar',
    '👑': 'Crown',
    '🧨': 'Firecracker',
    '🫠': 'Melting face',
    '💃': 'Woman dancing',
    '🫗': 'Pouring liquid',
    '🍾': 'Bottle with popping cork',
    '☕': 'Hot beverage',
    '🍅': 'Tomato',
    '🥧': 'Pie',
    '🌹': 'Rose',
    '🎤': 'Microphone',
    '🎺': 'Trumpet',
    '🥁': 'Drum',
    '📣': 'Megaphone',
    '🧯': 'Fire extinguisher',
    '🤗': 'Hugging face',
    '😘': 'Face blowing a kiss',
    '🎯': 'Bullseye',
}


def get(path):
    """Kept in the temporary folder, for GitHub gives only so many at once."""
    kept = os.path.join(tempfile.gettempdir(), 'vibecast-emoji', path.replace('/', '_'))
    if not os.path.exists(kept):
        os.makedirs(os.path.dirname(kept), exist_ok=True)
        with urllib.request.urlopen(FROM + urllib.parse.quote(path)) as r: data = r.read()
        with open(kept, 'wb') as f: f.write(data)
    with open(kept, 'rb') as f: return f.read()


def fetch(name):
    file = name.lower().replace(' ', '_')
    path = f'assets/{name}/Default/3D/{file}_3d_default.png' if name in SKIN else f'assets/{name}/3D/{file}_3d.png'
    return Image.open(io.BytesIO(get(path))).convert('RGBA')


def lay(*what):
    """Pictures over each other: (picture, size, angle, x, y, mirrored)."""
    all_ = Image.new('RGBA', (256, 256))
    for image, size, angle, x, y, mirrored in what:
        one = image.transpose(Image.FLIP_LEFT_RIGHT) if mirrored else image
        one = one.rotate(angle, Image.BICUBIC, expand=True)
        one = one.resize((round(one.width * size), round(one.height * size)), Image.LANCZOS)
        over = Image.new('RGBA', (256, 256)); over.paste(one, (round(x - one.width / 2), round(y - one.height / 2)))
        all_ = Image.alpha_composite(all_, over)
    return all_


def fill(image):
    """As large as it can be in its square, so that all of them are about the same size."""
    box = image.getchannel('A').point(lambda a: 255 if a > 12 else 0).getbbox()
    image = image.crop(box)
    by = 244 / max(image.size)
    image = image.resize((round(image.width * by), round(image.height * by)), Image.LANCZOS)
    out = Image.new('RGBA', (256, 256)); out.paste(image, ((256 - image.width) // 2, (256 - image.height) // 2))
    return out


def save(name, image):
    image = fill(image)
    image.resize((192, 192), Image.LANCZOS).save(f'{APP}/{name}.png', optimize=True)
    image.resize((128, 128), Image.LANCZOS).save(f'{PHONE}/{name}.webp', quality=86, method=6)


if __name__ == '__main__':
    for folder in (APP, PHONE):
        os.makedirs(folder, exist_ok=True)
        text = get('LICENSE').decode().replace('\r', '')
        with open(f'{folder}/LICENSE.txt', 'w', encoding='utf-8', newline='\n') as f: f.write('Most of these pictures are Fluent Emoji by Microsoft, https://github.com/microsoft/fluentui-emoji, some of them put together:\n\n' + text)
    with ThreadPoolExecutor(8) as many: found = dict(zip(FLUENT, many.map(fetch, FLUENT.values())))
    hand, bang = fetch('Raised hand'), fetch('Collision')
    for sign, image in found.items(): save('-'.join(f'{ord(c):x}' for c in sign), image)
    own = {name: draw.render(what) for name, what in draw.ALL.items()}
    own['slap'] = lay((bang, 0.72, 0, 84, 92, False), (hand, 0.80, 38, 148, 146, False))
    own['highfive'] = lay((bang, 0.62, 0, 128, 66, False), (hand, 0.66, 18, 176, 156, False), (hand, 0.66, -18, 80, 156, True))
    # These stand for an emoji. The others are only for what one does to somebody.
    signs = dict(blaster='1f52b', can='1f96b')
    for name, image in own.items(): save(signs.get(name, name), image)
    print(len(found) + len(own), 'pictures')
