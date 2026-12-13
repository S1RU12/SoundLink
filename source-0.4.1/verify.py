"""Compare a SoundLink 0.4.1 installer to local sources, without executing it."""
import hashlib, pathlib, sys, struct, zipfile
P = pathlib.Path
root = P(__file__).resolve().parent / "src"
name = "SoundLink-0.4.1-Setup.exe"
if len(sys.argv)!=2: sys.exit("Usage: python verify.py <installer.exe or release.zip>")
path=P(sys.argv[1])
if path.suffix.lower()==".zip":
    with zipfile.ZipFile(path) as z:
        if z.namelist().count(name)!=1 or z.getinfo(name).file_size>200000: sys.exit("Unexpected ZIP contents")
        data=z.read(name)
else: data=path.read_bytes()
digest=hashlib.sha256(data).hexdigest()
print("EXE SHA256:",digest)
if digest!="93b7c9333442bace102dfe1aed9a738f82369364005c014f7867aaafcb08441d":
    sys.exit("DIFFERENT installer: not the exact signed reference.")
source=(root/"SoundLink.cs").read_text(encoding="utf8")
setup=(root/"Setup.in").read_text(encoding="utf8").replace("SOURCE_HERE",source.replace('"','""'))
if setup.encode("utf8") not in data: sys.exit("Embedded source mismatch")
print("PASS: exact reference EXE and embedded C# sources")
def normalize(raw):
    b=bytearray(raw)
    pe=struct.unpack_from("<I",b,60)[0]
    opt=pe+24
    sec=opt+144
    pos,length=struct.unpack_from("<II",b,sec)
    if pos:
        if pos+length!=len(b):sys.exit("Unexpected certificate layout")
        del b[pos:]
    for i,n in [(pe+8,4),(opt+64,4),(sec,8)]: b[i:i+n]=bytes(n)
    return b+bytes(-len(b)%8)
if (root/name).exists():
    if normalize(data)!=normalize((root/name).read_bytes()):sys.exit("Rebuild differs")
    print("PASS: native rebuild matches after normalizing timestamp, checksum, signature and alignment")
else: print("Native comparison skipped. Run sh build.sh first on Linux.")
