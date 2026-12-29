import io
import json
import re
import sys
from importlib.util import find_spec
from pathlib import Path


def offline(event, args):
    if event in ('socket.connect', 'socket.getaddrinfo', 'socket.sendto'):
        raise PermissionError()


sys.addaudithook(offline)

import numpy as np
import onnxruntime as ort
from PIL import Image


def spans(mask, gap):
    indices = np.flatnonzero(mask)
    if not indices.size:
        return []
    runs = np.split(indices, np.flatnonzero(np.diff(indices) > gap) + 1)
    return [(int(run[0]), int(run[-1]) + 1) for run in runs]


def read_line(pixels, pad, session, labels):
    pixels = np.pad(pixels, ((pad, pad), (6, 6), (0, 0)), constant_values=255)
    width = max(8, round(pixels.shape[1] * 48 / pixels.shape[0]))
    resized = Image.fromarray(pixels).resize((width, 48), Image.Resampling.BILINEAR)
    tensor = np.asarray(resized, dtype=np.float32)[:, :, ::-1].transpose(2, 0, 1)[None] / 127.5 - 1
    scores = session.run(None, {session.get_inputs()[0].name: tensor})[0][0]
    # CTC emits a character on the first nonblank step of each run.
    ids = scores.argmax(1)
    steps = np.flatnonzero((ids != 0) & (np.r_[0, ids[:-1]] != ids))
    text = ''.join(labels[i] for i in ids[steps])
    centers = (steps + .5) * pixels.shape[1] / len(ids) - 6
    return text, centers, scores[steps, ids[steps]]


def document(image, model):
    # Only use projection for flat backgrounds with clearly separated text rows.
    grey = np.asarray(image.convert('L'))
    background = int(np.bincount(grey.ravel()).argmax())
    if 55 < background < 200 or np.count_nonzero(grey == background) < grey.size * .45:
        return None
    ink = grey < background - 55 if background >= 200 else grey > background + 55
    # Thin rules can cross text. Remove their uniform tint and preserve contrast underneath.
    if min(image.size) >= 80:
        vertical = ink.mean(0) > .87
        horizontal = ink.mean(1) > .87
        if (vertical.any() or horizontal.any()) and max(vertical.mean(), horizontal.mean()) < .15:
            rgb = np.array(image)
            for plane, rule in ((rgb, vertical), (rgb.swapaxes(0, 1), horizontal)):
                if not rule.any():
                    continue
                stripe = plane[:, rule].astype(np.int16)
                residual = np.median(stripe, axis=0).astype(np.int16) - stripe
                delta = residual.max(2) if background >= 200 else residual.min(2)
                plane[:, rule] = np.clip(background - delta[:, :, None] * 4, 0, 255)
            rgb[np.ix_(horizontal, vertical)] = background
            image = Image.fromarray(rgb)
            grey = np.asarray(image.convert('L'))
            ink = grey < background - 55 if background >= 200 else grey > background + 55
    rows = spans(ink.sum(1) > 1, 4)
    if not rows:
        return [] if not ink.any() else None
    if len(rows) > 80 or any(bottom - top > 100 for top, bottom in rows):
        return None
    typical = np.median([bottom - top for top, bottom in rows])
    parts = []
    for top, bottom in rows:
        height = bottom - top
        if height < 4 or (top == 0 or bottom == image.height) and height < typical * .45:
            continue
        cols = spans(ink[top:bottom].any(0), max(18, int(1.5 * height)))
        for left, right in cols:
            # Adjacent columns may use different font sizes. Trim each independently.
            occupied = np.flatnonzero(ink[top:bottom, left:right].any(1))
            start, end = top + int(occupied[0]), top + int(occupied[-1]) + 1
            if right - left > (end - start) * 85:
                return None
            parts.append((left, start, right, end))
    if not parts or len(parts) > 140:
        return None
    options = ort.SessionOptions()
    options.intra_op_num_threads = 3
    options.inter_op_num_threads = 1
    session = ort.InferenceSession(str(model), sess_options=options, providers=['CPUExecutionProvider'])
    labels = [''] + session.get_modelmeta().custom_metadata_map['character'].splitlines() + [' ']
    words = []
    for left, top, right, bottom in parts:
        h = bottom - top
        w = right - left
        pad = max(3, round(h * (.5 if w < h * 3 else .2)))
        pixels = np.asarray(image.crop((left, top, right, bottom)))
        if background < 128:
            pixels = 255 - pixels
        text, centers, confidence = read_line(pixels, pad, session, labels)
        if not text or len(text) != len(centers) or confidence.mean() < .65:
            return None
        # Touching parentheses can resemble O. Require a second reading that agrees everywhere else.
        for match in re.finditer(r'(?<=[a-z])O(?![A-Za-z0-9_])', text):
            i = match.start()
            if confidence[i] < .85:
                other, positions, scores = read_line(pixels, round(h * .37), session, labels)
                if (other == text[:i] + '()' + text[i+1:] and len(positions) == len(other)
                        and scores[i:i+2].min() > .4):
                    text, centers = other, positions
                break
        text = re.sub(r'(?<=[a-zA-Z0-9_])[(（][)）]', '()', text)
        text = re.sub(r'[(（]([\u3400-\u9fff]+)[)）]', r'（\1）', text)
        text = re.sub(r'（([^()（）]+)\)', r'（\1）', text).replace('／', '/')
        if text.startswith(('o', 'O', '。', '·', '○')) and len(text) > 1:
            marks = spans(ink[top:bottom, left:right].any(0), 1)
            if len(marks) > 1:
                end = marks[0][1]
                first = np.flatnonzero(ink[top:bottom, left:left+end].any(1))
                if end < h * .65 and len(first) < h * .65 and first[0] > h * .12 and marks[1][0] - end > h * .35:
                    text = ('○' if text[0] in 'oO。○' else '•') + text[1:]
        centers += left
        previous = None
        for match in re.finditer(r'[a-zA-Z0-9_$]+(?:[./\\-][a-zA-Z0-9_$]+)*(?:\(\)|\+\+)?|[^\s]', text):
            i, j = match.span()
            x = left if i == 0 else max(left, (centers[i-1] + centers[i]) / 2)
            edge = right if j == len(text) else min(right, (centers[j-1] + centers[j]) / 2)
            token = match.group()
            space = None
            if previous:
                a, b = previous[-1], token[0]
                space = text[i-1].isspace()
                if a in '○•·':
                    space = True
                elif '\u3400' <= a <= '\u9fff' and b.isascii() and (b.isalnum() or b in '$/'):
                    space = True
                elif '\u3400' <= b <= '\u9fff' and a.isascii() and (a.isalnum() or a in ')+/'):
                    space = True
                if a in '（【，。；：、！？' or b in '（）】，。；：、！？':
                    space = False
            words.append(dict(X=float(x), Y=top, Width=max(1, float(edge - x)), Height=h, Text=token, SpaceBefore=space))
            previous = token
    return words


data = sys.stdin.buffer.read().removeprefix(b'\xef\xbb\xbf')
model = Path(find_spec('rapidocr_onnxruntime').origin).parent / 'models' / 'ch_PP-OCRv4_rec_infer.onnx'
words = None
if model.is_file():
    with Image.open(io.BytesIO(data)) as source:
        if source.width * source.height <= 6000000:
            rgb = source.convert('RGB')
            if 'A' in source.getbands():
                rgb.paste('white', mask=source.getchannel('A').point(lambda a: 255 - a))
            words = document(rgb, model)
if words is None:
    from rapidocr_onnxruntime import RapidOCR
    items, _ = RapidOCR(det_limit_type='max', intra_op_num_threads=3, inter_op_num_threads=1)(data)
    words = []
    for box, text, score in items or []:
        x, y = zip(*box)
        if text.strip():
            words.append(dict(X=float(min(x)), Y=float(min(y)), Width=float(max(x) - min(x)), Height=float(max(y) - min(y)), Text=text))
print(json.dumps(dict(Source='PaddleOCR / RapidOCR', Words=words)))
