"""Render the screenshot-based 25 -> 27 -> 29 teaching loop."""
import argparse
import math
from pathlib import Path
import subprocess

from PIL import Image, ImageDraw, ImageFont
from generate_number_sum_tutorial import ease, imageio_ffmpeg, FONT, INK, GREEN, GOLD, SIZE, FPS, SECONDS

CLICKS = [(1.9, (990, 672), '25', (886, 560, 1096, 788)),
          (3.8, (1205, 672), '27', (1103, 560, 1310, 788)),
          (5.5, (676, 501), '29', (573, 385, 780, 615))]


def frame(source, time):
    image = source.copy().convert('RGB')
    draw = ImageDraw.Draw(image)
    paper = source.getpixel((20,20))[:3]
    draw.rectangle((1540,0,source.width,170), fill=paper)
    draw.rounded_rectangle((65,52,440,120),22,fill='#e5edcd')
    draw.text((252,86),'教學示範・自動重播',font=ImageFont.truetype(FONT,32),fill=INK,anchor='mm')

    complete = time >= 5.5 and time < 7.2
    # The actual game hides each correct button; reproduce that behavior here.
    for moment,(x,y),number,bounds in CLICKS:
        age = time-moment
        if age >= .3 and time < 7.2:
            draw.rectangle(bounds,fill=paper)
        if 0 <= age < .3:
            points=[(x,y-108),(x+100,y-55),(x+100,y+55),(x,y+108),(x-100,y+55),(x-100,y-55)]
            draw.line(points+[points[0]],fill=GREEN,width=9,joint='curve')
        if 0 <= age < .6:
            radius=24+age*90
            draw.ellipse((x-radius,y-radius,x+radius,y+radius),outline=GOLD,width=max(2,round(7*(1-age/.6))))

    draw.text((900,260),'25  →  27  →  29',font=ImageFont.truetype(FONT,65),fill=GREEN if complete else INK,anchor='mm')
    if time < 1.2:
        caption='由小到大，先找最小的數字'
    elif time < 3.1:
        caption='先點 25，答對的數字會消失'
    elif time < 4.7:
        caption='接著點 27'
    elif time < 5.5:
        caption='最後點 29'
    elif time < 7.2:
        caption='25 ＜ 27 ＜ 29，完成！'
        draw.line([(1265,255),(1290,280),(1338,222)],fill=GREEN,width=12,joint='curve')
    else:
        caption='再看一次：從最小的數字開始'
    draw.rounded_rectangle((270,805,1440,900),28,fill='#e5edcd',outline='#c1ce9b',width=2)
    draw.text((855,852),caption,font=ImageFont.truetype(FONT,42),fill=INK,anchor='mm')

    if 1.2 <= time < 6.1:
        if time < 3.1:
            p=ease((time-1.2)/.7); x,y=860+130*p,770-98*p
        elif time < 4.7:
            p=ease((time-3.1)/.7); x,y=990+215*p,672-45*math.sin(p*math.pi)
        else:
            p=ease((time-4.7)/.8); x,y=1205-529*p,672-171*p
        cursor=[(x,y),(x+9,y+62),(x+24,y+48),(x+39,y+75),(x+53,y+67),(x+37,y+41),(x+59,y+39)]
        draw.polygon(cursor,fill='white',outline=INK,width=4)
    if time >= 7.2:
        return Image.blend(image.resize(SIZE,Image.Resampling.LANCZOS),frame(source,0),ease((time-7.2)/.65))
    return image.resize(SIZE,Image.Resampling.LANCZOS)


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('source',type=Path)
    parser.add_argument('output',type=Path)
    args=parser.parse_args()
    args.output.mkdir(parents=True,exist_ok=True)
    source=Image.open(args.source).convert('RGB')
    ffmpeg=imageio_ffmpeg.get_ffmpeg_exe()
    mp4=args.output/'number-order-tutorial.mp4'
    command=[ffmpeg,'-y','-f','rawvideo','-vcodec','rawvideo','-s',f'{SIZE[0]}x{SIZE[1]}','-pix_fmt','rgb24','-r',str(FPS),'-i','-','-an','-vcodec','libx264','-crf','19','-preset','medium','-pix_fmt','yuv420p','-movflags','+faststart',str(mp4)]
    process=subprocess.Popen(command,stdin=subprocess.PIPE,stdout=subprocess.DEVNULL,stderr=subprocess.PIPE)
    gif=[]
    for index in range(FPS*SECONDS):
        picture=frame(source,index/FPS)
        process.stdin.write(picture.tobytes())
        if index%3==0: gif.append(picture.resize((800,446),Image.Resampling.LANCZOS))
    process.stdin.close()
    error=process.stderr.read().decode('utf-8',errors='replace')
    if process.wait()!=0: raise RuntimeError(error[-2000:])
    gif[0].save(args.output/'number-order-tutorial.gif',save_all=True,append_images=gif[1:],duration=[120 if i%2==0 else 130 for i in range(len(gif))],loop=0,optimize=True)
    sheet=Image.new('RGB',(1280,714),'white')
    for i,t in enumerate([.7,2.7,4.5,6.3]):
        sheet.paste(frame(source,t).resize((640,357)),((i%2)*640,(i//2)*357))
    sheet.save(args.output/'number-order-tutorial-storyboard.png')
    checked=subprocess.run([ffmpeg,'-i',str(mp4),'-f','null','-'],capture_output=True,text=True)
    if checked.returncode: raise RuntimeError(checked.stderr[-2000:])
    print(f'Created {mp4}: {SECONDS}s, {FPS}fps; decode passed.')


if __name__=='__main__': main()
