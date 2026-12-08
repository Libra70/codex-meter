"""Verify the RSA signature, section digests and certificate in Xiaomi toolkit 2.0.5 RPKs.

Format derived from the official @aiot-toolkit/aiotpack SignUtil, not an assumption that RPK is APK.
This verifier covers the outer package signature; the vendor installer remains the compatibility gate.
"""
import hashlib,struct
from cryptography import x509
from cryptography.hazmat.primitives import hashes,serialization
from cryptography.hazmat.primitives.asymmetric import padding

def u32(b,p=0):return struct.unpack_from('<I',b,p)[0]
def u64(b,p=0):return struct.unpack_from('<Q',b,p)[0]
def lp(b,p=0):
    n=u32(b,p);end=p+4+n
    if end>len(b):raise ValueError('Truncated RPK field')
    return b[p+4:end],end

def verify(raw):
    eocd=raw.rfind(b'PK\x05\x06')
    if eocd<0:raise ValueError('No ZIP directory')
    central=u32(raw,eocd+16)
    if raw[central-16:central]!=b'RPK Sig Block 42':raise ValueError('No RPK signature')
    size=u64(raw,central-24);start=central-size-8
    if start<0 or u64(raw,start)!=size:raise ValueError('Bad signing block size')
    p=start+8;main=None
    while p<central-24:
        n=u64(raw,p);kind=u32(raw,p+8)
        if n<4 or p+8+n>central-24:raise ValueError('Bad signing entry')
        if kind==0x01000101:main=raw[p+12:p+8+n]
        p+=8+n
    if main is None:raise ValueError('No signer')
    signers,end=lp(main)
    if end!=len(main):raise ValueError('Trailing signer data')
    signer,end=lp(signers)
    if end!=len(signers):raise ValueError('Unexpected multiple signers')
    signed,p=lp(signer);signatures,p=lp(signer,p);public,p=lp(signer,p)
    if p!=len(signer):raise ValueError('Trailing signature data')
    digests,p=lp(signed);certificates,p=lp(signed,p)
    certder,end=lp(certificates)
    if end!=len(certificates):raise ValueError('Unexpected certificate chain')
    cert=x509.load_der_x509_certificate(certder)
    if cert.public_key().public_bytes(serialization.Encoding.DER,serialization.PublicFormat.SubjectPublicKeyInfo)!=public:raise ValueError('Public key mismatch')
    sig,end=lp(signatures)
    if end!=len(signatures) or u32(sig)!=0x0103:raise ValueError('Unsupported signature algorithm')
    signature,end=lp(sig,4)
    if end!=len(sig):raise ValueError('Invalid signature')
    cert.public_key().verify(signature,signed,padding.PKCS1v15(),hashes.SHA256())
    digest,end=lp(digests)
    if end!=len(digests) or u32(digest)!=0x0103:raise ValueError('Unsupported digest')
    expected,end=lp(digest,4)
    footer=bytearray(raw[eocd:]);struct.pack_into('<I',footer,16,start)
    sections=[raw[:start],raw[central:eocd],footer]
    section_hashes=[hashlib.sha256(b'\xa5'+struct.pack('<I',len(s))+s).digest()for s in sections]
    actual=hashlib.sha256(b'\x5a'+struct.pack('<I',3)+b''.join(section_hashes)).digest()
    if actual!=expected:raise ValueError('Package content digest mismatch')
    return cert.fingerprint(hashes.SHA256()).hex()
