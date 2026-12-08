"""Keep native image views static so quota updates never reorder touch controls."""
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
SLOTS=64

def main():
    page=ROOT/'wearable/vela/src/pages/index/index.ux'
    text=page.read_text(encoding='utf-8')
    start=text.index('    <!-- display-slots:start -->')
    end=text.index('    <!-- display-slots:end -->')+len('    <!-- display-slots:end -->')
    lines=['    <!-- display-slots:start -->']
    for i in range(SLOTS):
        n='nodes['+str(i)+']'
        lines.append('    <image src="{{'+n+'.src}}" style="object-fit: contain; left: {{'+n+'.x}}px; top: {{'+n+'.y}}px; width: {{'+n+'.w}}px; height: {{'+n+'.h}}px;"></image>')
    lines.append('    <!-- display-slots:end -->')
    page.write_text(text[:start]+'\n'.join(lines)+text[end:],encoding='utf-8',newline='\n')

if __name__=='__main__':main()
