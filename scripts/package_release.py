"""Gather the matching public artifacts into one clearly versioned release folder."""
from pathlib import Path
import hashlib,shutil,subprocess,sys,zipfile
from versioning import ROOT,validate
from build_band import OUTPUT

def digest(path):return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    sys.stdout.reconfigure(encoding='utf-8')
    candidate='--candidate' in sys.argv[1:]
    version,_=validate()
    subprocess.run([sys.executable,str(ROOT/'scripts/test_band.py')],cwd=ROOT,check=True)
    windows=OUTPUT/f'CodexMeter-Windows-x64-v{version}.zip'
    exe=OUTPUT/f'windows-v{version}'/'CodexMeter.exe'
    apk=OUTPUT/'CodexMeter-Android.apk'
    rpk=OUTPUT/'CodexMeter-Band.rpk'
    if any(not f.is_file() for f in (windows,exe,apk,rpk)):raise RuntimeError('Build all components and package Windows first')
    with zipfile.ZipFile(windows) as z:
        if digest(exe)!=hashlib.sha256(z.read('CodexMeter.exe')).hexdigest():raise RuntimeError('Windows ZIP does not match current executable')
    category='待验证' if candidate else '发布包'
    folder=ROOT/'dist'/category/('v'+version)
    folder.mkdir(parents=True,exist_ok=True)
    files={
      f'CodexMeter-Windows-x64-v{version}.zip':windows,
      f'CodexMeter-Android-v{version}.apk':apk,
      f'CodexMeter-Band-v{version}.rpk':rpk}
    documentation={'THIRD_PARTY_NOTICES.md':ROOT/'docs/band/THIRD_PARTY_NOTICES.md'}
    change_note=ROOT/'docs/band'/f'v{version}更新说明.md'
    if change_note.is_file():documentation['本版更新说明.md']=change_note
    for name,source in files.items():shutil.copy2(source,folder/name)
    for name,source in documentation.items():shutil.copy2(source,folder/name)
    note=(
      f'额度 / Codex Meter v{version} '+('修复候选（尚未通过真机验收）' if candidate else '统一版本')+'\n\n'
      +('v0.4.2 已在小米手环 11 NFC 上验证同步和显示。本候选的新增界面与常亮仍需真机确认。\n\n' if candidate else '')+
      'Windows、安卓手机和手环使用同一版本号。\n'
      'Windows：解压 Windows ZIP 后运行 CodexMeter.exe。\n'
      '安卓：覆盖安装 APK，不要先卸载，以保留配对。\n'
      '手环：通过支持的安装工具导入 RPK，完成后重新连接小米运动健康。\n'
      '手环界面按小米手环 11 NFC 的固定像素布局设计。其他屏幕形状、比例或分辨率的手环可能出现错位、变形或裁切。\n'
      'APK 和 RPK 使用同一证书；不包含签名私钥、登录凭据、配对码或用户数据。\n'
      '额度页面可见时保持常亮，离开后恢复系统息屏；首页右滑退出，详情页另有退出按钮。\n'
      '电脑需开机并运行程序；手机需与电脑网络互通，手环连接手机。\n')
    (folder/'使用说明.txt').write_text(note,encoding='utf-8-sig')
    combined=folder/f'CodexMeter-All-v{version}.zip'
    all_files={'Windows/CodexMeter.exe':exe,
               f'Android/CodexMeter-Android-v{version}.apk':apk,
               f'Band/CodexMeter-Band-v{version}.rpk':rpk,
               '使用说明.txt':folder/'使用说明.txt'}
    all_files.update({name:folder/name for name in documentation})
    with zipfile.ZipFile(combined,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as z:
        for name,source in all_files.items():z.write(source,name)
    with zipfile.ZipFile(combined) as z:
        if set(z.namelist())!=set(all_files) or z.testzip():raise AssertionError('Combined release ZIP invalid')
        for name,source in all_files.items():
            if hashlib.sha256(z.read(name)).hexdigest()!=digest(source):raise AssertionError('Combined file mismatch: '+name)
    public_names=[*files,*documentation,'使用说明.txt',combined.name]
    (folder/'SHA256.txt').write_text(''.join(digest(folder/name)+'  '+name+'\n' for name in public_names),encoding='utf-8')
    (ROOT/'dist'/'从这里开始.txt').write_text(
        f'额度 / Codex Meter '+('修复候选' if candidate else '当前版本')+f'：v{version}\n\n'
        f'{category}\\v{version}：'+('尚未通过手环真机验收，不自动安装。\n' if candidate else '可以安装或分享的文件。\n')+
        ('发布包\\v0.4.0：保留正式电脑和手机文件；已知有黑屏问题的手环包及 All 套装已撤下。\n' if candidate else '')+
        '  All ZIP：电脑、手机和手环的完整套装。\n'
        '  Windows ZIP：仅给 Windows 电脑使用或分享。\n'
        '  Android APK：安装到安卓手机。\n'
        '  Band RPK：通过支持的工具安装到手环。\n\n'
        '构建文件：程序运行和后续构建需要的文件，不用手动整理。\n',
        encoding='utf-8-sig')
    print('Unified release: '+str(folder))

if __name__=='__main__':main()
