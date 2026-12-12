#!/usr/bin/env bash
# Builds tests/fixtures/ntfs-sample.img.gz: a small real NTFS volume used to check that the MFT
# engine finds exactly what folder enumeration finds. Needs Linux with ntfs-3g and FUSE (root).
set -euo pipefail
cd "$(dirname "$0")"
img=$(mktemp /tmp/ntfs-XXXX.img)
mnt=$(mktemp -d)
truncate -s 96M "$img"
mkntfs -F -Q -q -L WinMedicTest "$img" 2>/dev/null
ntfs-3g "$img" "$mnt" -o streams_interface=windows
python3 - "$mnt" <<'PY'
import os, random, sys
random.seed(42)
root = sys.argv[1]
def write(path, size):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'wb') as f:
        f.write(os.urandom(min(size, 4096)) * (size // 4096) + os.urandom(size % 4096) if size > 4096 else os.urandom(size))
# resident (tiny), non-resident and sparse files, nested folders deeper than the scan depth
for d in range(6):
    for s in range(random.randint(0, 4)):
        base = os.path.join(root, f"dir{d}", f"sub{s}")
        for i in range(random.randint(1, 25)):
            write(os.path.join(base, f"file{i}.dat"), random.choice([0, 12, 300, 900, 5000, 70000]))
        deep = os.path.join(base, "a", "b", "c", "d")
        write(os.path.join(deep, "deep.bin"), 4321)
write(os.path.join(root, "rootfile.txt"), 777)
# a folder with many entries (index allocation instead of a resident index)
for i in range(600):
    write(os.path.join(root, "many", f"item{i:04d}.txt"), 100 + i)
# large files (sparse: big logical size, little space)
for d in ("dir1", "dir2", "dir3"):
    os.makedirs(os.path.join(root, d), exist_ok=True)
with open(os.path.join(root, "dir1", "big.iso"), "wb") as f:
    f.truncate(250_000)
with open(os.path.join(root, "huge-sparse.vhdx"), "wb") as f:
    f.truncate(5_000_000_000)
# hard link: counted once per link, like enumeration does
os.link(os.path.join(root, "dir1", "big.iso"), os.path.join(root, "dir2", "big-link.iso"))
# a long name (Win32 namespace) next to a DOS-compatible one
write(os.path.join(root, "dir3", "A very long file name with spaces and ñ.txt"), 2048)
# an alternate data stream must not be counted
with open(os.path.join(root, "rootfile.txt:secret"), "wb") as f:
    f.write(b"x" * 50000)
PY
sync
umount "$mnt"
gzip -9 -c "$img" > ntfs-sample.img.gz
rm -f "$img"; rmdir "$mnt"
ls -la ntfs-sample.img.gz
