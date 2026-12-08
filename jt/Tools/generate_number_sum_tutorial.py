"""Create a deterministic looping tutorial from the actual game screenshot."""
import argparse
import math
import os
from pathlib import Path
import subprocess
import sys

from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, str(Path(os.environ['TEMP']) / 'ltc-video-tools'))
sys.path.insert(0, str(Path(os.environ['LOCALAPPDATA']) / 'Temp' / 'ltc-video-tools'))
import imageio_ffmpeg

FPS, SECONDS = 24, 8
SIZE = (1280, 714)
INK, GREEN, GOLD = '#2a5258', '#258948', '#e89b27'
FONT = 'C:/Windows/Fonts/kaiu.ttf'


def ease(value):
    value = min(1, max(0, value))
    return value * value * (3 - 2 * value)


def frame(source, time):
    image = source.copy().convert('RGB')
    draw = ImageDraw.Draw(image)
    paper = source.getpixel((20, 20))[:3]
    # Hide live-only HUD values and the player ID in the shareable teaching clip.
    draw.rectangle((490, 105, 750, 175), fill=paper)
    draw.rectangle((1060, 105, 1280, 175), fill=paper)
    draw.rectangle((1550, 0, source.width, 170), fill=paper)
    draw.rounded_rectangle((65, 52, 440, 120), 22, fill='#e5edcd')
    draw.text((252, 86), '教學示範・自動重播', font=ImageFont.truetype(FONT, 32), fill=INK, anchor='mm')

    selected6 = time >= 2.2 and time < 7.2
    complete = time >= 4.8 and time < 7.2
    for x, selected in [(665, selected6), (1145, complete)]:
        if selected:
            points = [(x, 403), (x+105, 459), (x+105, 564), (x, 622), (x-105, 564), (x-105, 459)]
            draw.line(points+[points[0]], fill=GREEN, width=9, joint='curve')

    draw.rectangle((555, 230, 1260, 345), fill=paper)
    equation = '6 ＋ 15 ＝ 21' if complete else ('6 ＋ ＿＿ ＝ 21' if selected6 else '＿＿ ＋ ＿＿ ＝ 21')
    draw.text((900, 288), equation, font=ImageFont.truetype(FONT, 68), fill=GREEN if complete else INK, anchor='mm')
    if time < 1.6:
        pulse = 5 + round(2 * math.sin(time * math.pi * 2))
        draw.rounded_rectangle((1115, 231, 1250, 341), 22, outline=GOLD, width=pulse)
        caption = '先看目標：加起來要等於 21'
    elif time < 3.6:
        caption = '先點選 6'
    elif time < 4.8:
        caption = '再點選 15'
    elif time < 7.2:
        caption = '6 ＋ 15 ＝ 21，完成！'
        draw.line([(1243,284),(1268,309),(1310,252)],fill=GREEN,width=12,joint='curve')
    else:
        caption = '再看一次，找出加起來等於目標的數字'
    draw.rounded_rectangle((255, 720, 1440, 835), 30, fill='#e5edcd', outline='#c1ce9b', width=2)
    draw.text((847, 777), caption, font=ImageFont.truetype(FONT, 43), fill=INK, anchor='mm')

    # A cursor moves to each real button; expanding rings show the two clicks.
    if 1.6 <= time < 5.5:
        if time < 2.2:
            progress = ease((time-1.6)/.6)
            x, y = 870+(665-870)*progress, 660+(510-660)*progress
        elif time < 3.6:
            x, y = 665, 510
        elif time < 4.8:
            progress = ease((time-3.6)/1.2)
            x, y = 665+480*progress, 510-65*math.sin(progress*math.pi)
        else:
            x, y = 1145, 510
        for moment, center in [(2.2,665),(4.8,1145)]:
            age = time-moment
            if 0 <= age < .55:
                radius = 26+age*95
                draw.ellipse((center-radius,510-radius,center+radius,510+radius), outline=GOLD, width=max(2,round(7*(1-age/.55))))
        cursor = [(x,y),(x+9,y+62),(x+24,y+48),(x+39,y+75),(x+53,y+67),(x+37,y+41),(x+59,y+39)]
        draw.polygon(cursor,fill='white',outline=INK,width=4)

    # Return to the initial state before the boundary, so replay has no abrupt cut.
    if time >= 7.2:
        clean = frame(source, 0)
        return Image.blend(image.resize(SIZE,Image.Resampling.LANCZOS), clean, ease((time-7.2)/.65))
    return image.resize(SIZE, Image.Resampling.LANCZOS)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('source', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    source = Image.open(args.source).convert('RGB')
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    mp4 = args.output / 'number-sum-tutorial.mp4'
    command = [ffmpeg,'-y','-f','rawvideo','-vcodec','rawvideo','-s',f'{SIZE[0]}x{SIZE[1]}','-pix_fmt','rgb24','-r',str(FPS),'-i','-','-an','-vcodec','libx264','-crf','19','-preset','medium','-pix_fmt','yuv420p','-movflags','+faststart',str(mp4)]
    process = subprocess.Popen(command,stdin=subprocess.PIPE,stdout=subprocess.DEVNULL,stderr=subprocess.PIPE)
    gif_frames = []
    for index in range(FPS*SECONDS):
        picture = frame(source,index/FPS)
        process.stdin.write(picture.tobytes())
        if index % 3 == 0:
            gif_frames.append(picture.resize((800,446),Image.Resampling.LANCZOS))
    process.stdin.close()
    error = process.stderr.read().decode('utf-8',errors='replace')
    if process.wait() != 0:
        raise RuntimeError(error[-3000:])
    gif_frames[0].save(args.output/'number-sum-tutorial.gif',save_all=True,append_images=gif_frames[1:],duration=125,loop=0,optimize=True)
    frame(source,5.6).save(args.output/'number-sum-tutorial-preview.png')
    # A compact storyboard makes the important teaching steps reviewable.
    sheet = Image.new('RGB',(1280,714*2),'white')
    for i,t in enumerate([.8,2.9,4.2,5.7]):
        sheet.paste(frame(source,t).resize((640,357)),((i%2)*640,(i//2)*357))
    sheet.crop((0,0,1280,714)).save(args.output/'number-sum-tutorial-storyboard.png')
    result = subprocess.run([ffmpeg,'-i',str(mp4),'-f','null','-'],capture_output=True,text=True)
    if result.returncode:
        raise RuntimeError('Encoded video did not decode successfully: '+result.stderr[-1500:])
    print(f'Created {mp4}: {SECONDS}s, {FPS}fps, {SIZE[0]}x{SIZE[1]}, H.264; GIF loops forever.')


if __name__ == '__main__':
    main()
