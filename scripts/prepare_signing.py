"""Create a local signing identity on first build; never replace an existing key or print its password."""
from pathlib import Path
import os,secrets,subprocess
ROOT=Path(__file__).resolve().parents[1]
def ensure_signing_key():
    folder=ROOT/'.keys';folder.mkdir(exist_ok=True)
    key=folder/'codexmeter.keystore';password=folder/'password.txt'
    if key.exists() and not password.exists():raise RuntimeError('Existing signing key has no password file; restore the matching password, do not replace the key')
    if not password.exists():password.write_text(secrets.token_hex(24),encoding='utf-8')
    if not password.read_text(encoding='utf-8').strip():raise RuntimeError('Signing password file is empty')
    if not key.exists():
        keytool=next((ROOT/'.tools/jdk').glob('*/bin/keytool.exe'),None)
        if keytool is None:raise RuntimeError('Run scripts/prepare_android.py first')
        env=os.environ.copy();env['METER_KEY_PASSWORD']=password.read_text(encoding='utf-8').strip()
        subprocess.run([str(keytool),'-genkeypair','-noprompt','-storetype','PKCS12','-keystore',str(key),'-alias','meter','-keyalg','RSA','-keysize','2048','-validity','36500','-dname','CN=Codex Meter Personal','-storepass:env','METER_KEY_PASSWORD','-keypass:env','METER_KEY_PASSWORD'],env=env,check=True)
    return key,password
if __name__=='__main__':ensure_signing_key();print('Local signing identity ready')
