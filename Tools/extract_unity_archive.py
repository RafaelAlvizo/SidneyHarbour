"""Read-only NSISBI solid LZMA chunk extraction; never execute installer code.
Format references: NSISBI, and 7-Zip's compiled NSIS string/opcode layout.
All output paths are checked to remain under the selected portable editor root.
"""
import pathlib,struct,lzma,json,sys
ROOT=pathlib.Path(__file__).resolve().parents[2]/'Toolchain'
SOURCE=ROOT/'UnitySetup64-6000.6.4f1.exe'
DEST=ROOT/'UnityPortable'
def chunks():
    with SOURCE.open('rb') as f:
        prefix=f.read(300000);start=prefix.index(b'NullsoftInst')-8
        f.seek(start+36)
        while True:
            size=int.from_bytes(f.read(3),'little')
            if not size:break
            b=f.read(size);p=b[0]
            filters=[{'id':lzma.FILTER_LZMA1,'lc':p%9,'lp':p//9%5,'pb':p//45,'dict_size':int.from_bytes(b[1:5],'little')}]
            dec=lzma.LZMADecompressor(format=lzma.FORMAT_RAW,filters=filters)
            yield dec.decompress(b[5:])
class Reader:
    def __init__(self):self.source=iter(chunks());self.buffer=bytearray();self.pos=0
    def read(self,n):
        while len(self.buffer)<n:self.buffer.extend(next(self.source))
        d=bytes(self.buffer[:n]);del self.buffer[:n];self.pos+=n;return d
    def skip(self,n):
        while n:
            if not self.buffer:self.buffer.extend(next(self.source))
            a=min(n,len(self.buffer));del self.buffer[:a];self.pos+=a;n-=a
def extract():
    r=Reader();length=struct.unpack('<Q',r.read(8))[0];header=r.read(length)
    (ROOT/'compiled-header.bin').write_bytes(header)
    blocks=[struct.unpack_from('<II',header,4+i*8) for i in range(8)]
    entry,count=blocks[2];strings=blocks[3][0];end=blocks[4][0];table=header[strings:end]
    names=['CMDLINE','INSTDIR','OUTDIR','EXEDIR','LANGUAGE','TEMP','PLUGINSDIR','EXEPATH','EXEFILE','HWNDPARENT','_CLICK','_OUTDIR']
    variables={20+i:'$'+name for i,name in enumerate(names)}
    def string(offset):
        output=[];p=offset*2
        while p+2<=len(table):
            c=struct.unpack_from('<H',table,p)[0];p+=2
            if c==0:break
            if c in (1,2,3,4):
                n=struct.unpack_from('<H',table,p)[0];p+=2
                idx=(n&127)|(((n>>8)&127)<<7)
                output.append(variables.get(idx,'$VAR'+str(idx)) if c==3 else chr(n) if c==4 else '')
            else:output.append(chr(c))
        return ''.join(output)
    print('Header ready',length,blocks,flush=True)
    outdir='';baseout='$INSTDIR';entries=[]
    for i in range(count):
        if i%10000==0:print('Parsing command',i,flush=True)
        cmd,*p=struct.unpack_from('<9I',header,entry+i*36)
        if cmd==25 and p[0] in (10,14):
            value=string(p[1])
            if '$' not in value and len(value)<512:variables[p[0]]=value
        elif cmd==11 and p[1]:
            value=string(p[0])
            if value.startswith('$INSTDIR'):baseout=value
            outdir=value.replace('$_OUTDIR',baseout).replace('$OUTDIR',baseout)
        elif cmd==20:
            name=string(p[1]);path=(outdir+'/'+name).replace('\\','/').replace('$INSTDIR/','').replace('$_OUTDIR/','')
            offset=p[2]|(p[3]<<32)
            if '$' not in path and name and ':' not in path:
                path=path.lstrip('/')
                if '..' in pathlib.PurePosixPath(path).parts:raise ValueError('Archive path escapes destination')
                entries.append((offset,path))
    manifest=sorted(set(entries));(ROOT/'unity-file-manifest.json').write_text(json.dumps(manifest,indent=2))
    print('Parsed',count,'commands;',len(manifest),'file references; header',length,flush=True)
    print(manifest[:12],flush=True)
    if '--list' in sys.argv:return
    start=r.pos;written=0
    grouped={}
    for offset,path in manifest:grouped.setdefault(offset,[]).append(path)
    for index,(offset,paths) in enumerate(sorted(grouped.items())):
        wanted=start+offset
        if wanted<r.pos:raise ValueError(('Non-monotonic offset',wanted,r.pos,paths))
        r.skip(wanted-r.pos);length=struct.unpack('<Q',r.read(8))[0]
        if length>2**31:raise ValueError(('Unexpected file length',length,paths))
        outputs=[]
        for path in paths:
            dest=DEST/path;dest.parent.mkdir(parents=True,exist_ok=True);outputs.append(dest.open('wb'))
        remaining=length
        try:
            while remaining:
                data=r.read(min(remaining,2**20));remaining-=len(data)
                for out in outputs:out.write(data)
        finally:
            for out in outputs:out.close()
        written+=length
        if index%300==0:print(index,'files,',round(written/1e9,2),'GB',paths[0],flush=True)
    print('PORTABLE UNITY READY',len(grouped),'files',written,flush=True)
if __name__=='__main__':extract()
