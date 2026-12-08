"""Obtain the SDK from Xiaomi's official interconnect demo and reuse this project's Android signing key."""
from pathlib import Path
import hashlib, io, urllib.request, zipfile

ROOT=Path(__file__).resolve().parents[1]
URL='https://cdn.cnbj3-fusion.fds.api.mi-img.com/quickapp-vela/interconnect_dev_test_demo.zip'
SHA256='8e3d74eebda558e2bef45e32f0965c5b77ef939a06cdc55136929f9427a95ca7'

def main():
    from prepare_signing import ensure_signing_key
    ensure_signing_key()
    out=ROOT/'.tools/xiaomi-official';out.mkdir(parents=True,exist_ok=True)
    archive=out/'interconnect-demo.zip'
    if not archive.exists():urllib.request.urlretrieve(URL,archive)
    if hashlib.sha256(archive.read_bytes()).hexdigest()!=SHA256:raise RuntimeError('Xiaomi demo checksum mismatch')
    sdk=out/'sdk';sdk.mkdir(exist_ok=True)
    with zipfile.ZipFile(archive)as z:
        aar=z.read('interconnect_dev_test_demo/libs/xms-wearable-lib_1.4_release.aar')
    with zipfile.ZipFile(io.BytesIO(aar))as z:(sdk/'classes.jar').write_bytes(z.read('classes.jar'))
    # Android keytool creates PKCS#12 by default; nothing leaves this computer.
    from cryptography.hazmat.primitives.serialization import pkcs12,Encoding,PrivateFormat,NoEncryption
    keyfile=ROOT/'.keys/codexmeter.keystore';password=(ROOT/'.keys/password.txt').read_text().strip().encode()
    key,cert,_=pkcs12.load_key_and_certificates(keyfile.read_bytes(),password)
    for mode in ('debug','release'):
        sign=ROOT/'wearable/vela/sign'/mode;sign.mkdir(parents=True,exist_ok=True)
        (sign/'private.pem').write_bytes(key.private_bytes(Encoding.PEM,PrivateFormat.PKCS8,NoEncryption()))
        (sign/'certificate.pem').write_bytes(cert.public_bytes(Encoding.PEM))
    from cryptography.hazmat.primitives import hashes
    (sdk/'certificate-sha256.txt').write_text(cert.fingerprint(hashes.SHA256()).hex())
    icon=ROOT/'wearable/vela/src/common/icon.png'
    if not icon.exists():
        import subprocess
        subprocess.run(['powershell','-NoProfile','-ExecutionPolicy','Bypass','-File',str(ROOT/'scripts/generate_logo.ps1')],check=True)
    print('Official Xiaomi SDK ready; Android and Vela use the same local certificate.')
if __name__=='__main__':main()
