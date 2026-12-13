import subprocess as s,struct as t,re
from pathlib import Path as P
a=P('Setup.in').read_text().replace('SOURCE_HERE',P('SoundLink.cs').read_text().replace('"','""'))
P('Setup.cs').write_text(a)
P('payload.h').write_text(','.join(map(str,a.encode())))
def run(c):s.check_call(c,shell=True)
run("gcc -c -Os -mabi=ms -fshort-wchar -fno-asynchronous-unwind-tables -fno-stack-protector -fno-pie -mcmodel=large -fno-merge-constants boot.c")
P('k.def').write_text('LIBRARY KERNEL32.dll\nEXPORTS\n'+'\n'.join(x.split()[-1] for x in s.getoutput('nm -u boot.o').splitlines() if 'MessageBox' not in x))
run("ld -mi386pep -shared k.def -o k.dll --out-implib k.a 2>/dev/null || test -s k.a")
run("objcopy -R .comment -R .note.GNU-stack --add-symbol strings=.rodata:0,global --add-symbol mem=.bss:0,global --add-symbol dat=.data:0,global -O pe-x86-64 boot.o win.o")
b=bytearray(open('win.o','rb').read())
d,r=t.unpack_from('<II',b,40)
syms={m[2]:int(m[1]) for m in re.finditer(r'\[ *(\d+)\].* (\S+)$',s.getoutput('objdump -t win.o'),re.M)}
ls=re.findall(r'(\w+) R_X86_64_64 +(\S+?)(?:\+(0x\w+))?$',s.getoutput('objdump -r boot.o'),re.M)
assert len(ls)==t.unpack_from('<H',b,52)[0]
for j,(off,sym,v) in enumerate(ls):
 assert int(off,16)==t.unpack_from('<I',b,r+j*10)[0]
 t.pack_into('<I',b,r+j*10+4,syms[{'.rodata':'strings','.bss':'mem','.data':'dat'}.get(sym,sym)])
 t.pack_into('<Q',b,d+int(off,16),int(v or '0',16))
open('fix.o','wb').write(b)
run("ld -mi386pep --subsystem windows -e start fix.o k.a ../u.a -o SoundLink-0.4.1-Setup.exe")
