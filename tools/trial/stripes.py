# A GameCube program of our own: moving stripes and a tone. Nothing in it is anybody else's.
import struct,sys
c=[];L={};F=[]
def w(x): c.append(x&0xffffffff)
def li32(r,v): w(15<<26|r<<21|(v>>16)); w(24<<26|r<<21|r<<16|(v&0xffff))
def addi(d,a,i): w(14<<26|d<<21|a<<16|(i&0xffff))
def stw(s,a,o): w(36<<26|s<<21|a<<16|o)
def sth(s,a,o): w(44<<26|s<<21|a<<16|o)
def lhz(d,a,o): w(40<<26|d<<21|a<<16|o)
def andi(a,s,i): w(28<<26|s<<21|a<<16|i)
def add(d,a,b): w(31<<26|d<<21|a<<16|b<<11|266<<1)
def or_(a,s,b): w(31<<26|s<<21|a<<16|b<<11|444<<1)
def slwi(a,s,n): w(21<<26|s<<21|a<<16|n<<11|0<<6|(31-n)<<1)
def cmpwi(a,i): w(11<<26|a<<16|(i&0xffff))
def lab(n): L[n]=len(c)
def bc(bo,bi,n): F.append((len(c),n,'c')); w(16<<26|bo<<21|bi<<16)
def b(n): F.append((len(c),n,'b')); w(18<<26)
blt=lambda n:bc(12,0,n); bge=lambda n:bc(4,0,n); bne=lambda n:bc(4,2,n)
XFB=0x00100000; SND=0x00200000
li32(3,0xCC002000)
for off,v in [(0x04,0x476901AD),(0x08,0x02EA5140),(0x0C,0x00030018),(0x10,0x00020019),(0x14,0x410C410C),(0x18,0x40ED40ED),
  (0x1C,0x10000000|XFB>>5),(0x24,0x10000000|(XFB+1280)>>5),(0x30,0x110701AE),(0x34,0x10010001),(0x4C,0x1AE771F0),(0x50,0x0DB4A574),(0x54,0x00C1188E),(0x58,0xC4C0CBE2),(0x5C,0xFCECDECF),(0x60,0x13130F08),(0x64,0x00080C0F)]:
    li32(4,v); stw(4,3,off)
for off,v in [(0x48,0x2850),(0x4A,0x0100),(0x6C,0),(0x00,0x0F06),(0x02,0x0001)]: li32(4,v); sth(4,3,off)
# a square tone of 375 Hz
li32(5,0xC0000000|SND); addi(6,0,0)
lab('s'); li32(7,0x18001800); andi(8,6,64); cmpwi(8,0); bne('hi'); b('st')
lab('hi'); li32(7,0xE800E800)
lab('st'); stw(7,5,0); addi(5,5,4); addi(6,6,1); cmpwi(6,1024); blt('s')
li32(9,0xCC005000)
for off,v in [(0x30,SND>>16),(0x32,SND&0xffff),(0x36,0x8000|128)]: li32(4,v); sth(4,9,off)
addi(10,0,0)
lab('frame'); li32(5,0xC0000000|XFB); addi(11,0,0)
lab('row'); add(12,11,10); andi(12,12,0xFF); slwi(13,12,24); slwi(14,12,8); or_(13,13,14); li32(14,0x005000C0); or_(13,13,14); addi(15,0,0)
lab('px'); stw(13,5,0); addi(5,5,4); addi(15,15,1); cmpwi(15,320); blt('px')
addi(11,11,1); cmpwi(11,480); blt('row')
addi(10,10,3)
lab('w1'); lhz(4,3,0x2C); andi(4,4,0x7FF); cmpwi(4,262); blt('w1')
lab('w2'); lhz(4,3,0x2C); andi(4,4,0x7FF); cmpwi(4,262); bge('w2')
b('frame')
for i,n,k in F:
    d=(L[n]-i)*4; c[i]|= d&0xfffc if k=='c' else d&0x3fffffc
code=b''.join(struct.pack('>I',x) for x in c); code+=b'\0'*(65536-len(code))
h=bytearray(0x100); struct.pack_into('>I',h,0,0x100); struct.pack_into('>I',h,0x48,0x80003100); struct.pack_into('>I',h,0x90,len(code)); struct.pack_into('>I',h,0xE0,0x80003100)
open(sys.argv[1],'wb').write(h+code); print(len(h+code))
