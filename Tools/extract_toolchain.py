"""Extract archives only; does not run installers or register system software."""
import pathlib, subprocess, sys
root=pathlib.Path(__file__).resolve().parents[2]/'Toolchain'
import olefile
msi=olefile.OleFileIO(str(root/'7zip.msi'))
for stream in msi.listdir():
    data=msi.openstream(stream).read()
    if data.startswith(b'MSCF'):
        cab=root/'7zip.cab'; cab.write_bytes(data)
        dest=root/'7zip'; dest.mkdir(exist_ok=True)
        subprocess.run(['expand.exe','-F:*',str(cab),str(dest)],check=True)
        print('Extracted portable archiver',flush=True)
