#!/usr/bin/env bash
# Windows 11 in QEMU/KVM on a GitHub Linux runner: install, capture in one copy, restore into another fresh copy.
# usage: run.sh <iso|base|capture|restore>   (WORK: big scratch disk, APP: published Rekit, OUT: results)
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); mkdir -p "$WORK" "$OUT/screens"; cd "$WORK"

# Bytes the VM has read from the Windows CD so far.
cd_bytes() { local n; n=$(echo 'info blockstats' | socat -t1 - UNIX-CONNECT:mon.sock 2>/dev/null | tr -d '\r' | sed -n 's/^cd[: ].*rd_bytes=\([0-9]*\).*/\1/p' | head -1) || true; echo "${n:-0}"; }

vm() { # vm <name> <os disk> <minutes> [extra qemu args]
  local name=$1 disk=$2 mins=$3; shift 3
  rm -f mon.sock
  qemu-system-x86_64 -name "$name" -machine q35,accel=kvm -cpu host,hv_relaxed,hv_spinlocks=0x1fff,hv_vapic,hv_time \
    -smp 4 -m 8G -vga std -display none -monitor unix:mon.sock,server,nowait -usb -device usb-tablet \
    -drive if=pflash,format=raw,readonly=on,file=/usr/share/OVMF/OVMF_CODE_4M.fd -drive if=pflash,format=raw,file=vars.fd \
    -drive if=none,id=os,file="$disk",format=qcow2,cache=unsafe,discard=unmap -device ide-hd,drive=os,bus=ide.0,bootindex=0 \
    -nic user,model=e1000e "$@" &
  local pid=$! start=$SECONDS shot=-999 booted=
  while kill -0 $pid 2>/dev/null; do
    # "Press any key to boot from CD": press Enter only until the CD starts loading. One press too many lands on Setup's Cancel button.
    if [ "$name" = base ] && [ -z "$booted" ] && [ $((SECONDS - start)) -lt 60 ]; then
      if [ "$(cd_bytes)" -gt 30000000 ]; then booted=1; echo "CD booting after $((SECONDS - start)) s"; else echo 'sendkey ret' | socat - UNIX-CONNECT:mon.sock >/dev/null 2>&1 || true; sleep 1; fi
      continue
    fi
    if [ $((SECONDS - shot)) -ge 120 ]; then shot=$SECONDS
      echo "screendump $WORK/s.ppm" | socat - UNIX-CONNECT:mon.sock >/dev/null 2>&1 || true; sleep 1
      pnmtopng s.ppm > "$OUT/screens/$name-$(printf %03d $(((SECONDS - start) / 60)))min.png" 2>/dev/null || true
    fi
    if [ $((SECONDS - start)) -gt $((mins * 60)) ]; then echo "$name timed out after $mins min"; kill $pid; wait $pid || true; return 1; fi
    sleep 5
  done
  wait $pid; echo "$name: $(((SECONDS - start) / 60)) min"
}

mount_bundle() { loop=$(sudo losetup -fP --show bundle.raw); sudo mkdir -p /mnt/bundle; sudo mount -t ntfs-3g "${loop}p1" /mnt/bundle; }
umount_bundle() { sudo umount /mnt/bundle; sudo losetup -d "$loop"; }
collect() { mount_bundle; sudo cp -r /mnt/bundle/RekitVM/out "$OUT/$1"; for f in checklist.md report.md state.json restore logs; do sudo cp -r "/mnt/bundle/RekitBundle/$f" "$OUT/$1/" 2>/dev/null || true; done; sudo chown -R "$USER" "$OUT"; umount_bundle; }

case $1 in
iso)
  # Windows 11 Enterprise evaluation (24H2) from Microsoft's download CDN. The Evaluation Center page itself refuses
  # automated visits; when this link retires, get the new one there in a browser and set WINDOWS_ISO_URL.
  url=${WINDOWS_ISO_URL:-https://software-static.download.prss.microsoft.com/dbazure/888969d5-f34g-4e03-ac9d-1f9786c66749/26100.1742.240906-0331.ge_release_svc_refresh_CLIENTENTERPRISEEVAL_OEMRET_x64FRE_en-us.iso}
  curl -fL --retry 3 -sS -o win.iso "$url"; ls -lh win.iso; sha256sum win.iso ;;
base)
  mkdir -p ans; cp "$here/autounattend.xml" "$here/base.ps1" ans/; genisoimage -quiet -J -r -V REKITANS -o ans.iso ans
  cp /usr/share/OVMF/OVMF_VARS_4M.fd vars.fd; qemu-img create -q -f qcow2 base.qcow2 100G
  vm base base.qcow2 35 -drive if=none,id=cd,file=win.iso,media=cdrom,readonly=on -device ide-cd,drive=cd,bus=ide.1,bootindex=1 \
    -drive if=none,id=ans,file=ans.iso,media=cdrom,readonly=on -device ide-cd,drive=ans,bus=ide.2
  rm win.iso; cp vars.fd vars-base.fd; ls -lhs base.qcow2 ;;
capture|restore)
  if [ "$1" = capture ]; then
    truncate -s 40G bundle.raw; sgdisk -n1:0:0 -t1:0700 bundle.raw >/dev/null
    loop=$(sudo losetup -fP --show bundle.raw); sudo mkfs.ntfs -Q -q -L REKITBUNDLE "${loop}p1"; sudo losetup -d "$loop"
  fi
  mount_bundle
  sudo rm -rf /mnt/bundle/RekitVM; sudo mkdir -p /mnt/bundle/RekitVM/out /mnt/bundle/RekitVM/app
  sudo cp "$here/$1.ps1" /mnt/bundle/RekitVM/phase.ps1; sudo cp "$here/../check-manifest.ps1" /mnt/bundle/RekitVM/; sudo cp "$APP"/Rekit.exe "$APP"/Rekit.com /mnt/bundle/RekitVM/app/
  umount_bundle
  cp vars-base.fd vars.fd; rm -f os.qcow2; qemu-img create -q -f qcow2 -b base.qcow2 -F qcow2 os.qcow2
  ok=0; vm "$1" os.qcow2 80 -drive if=none,id=b,file=bundle.raw,format=raw,cache=unsafe -device ide-hd,drive=b,bus=ide.3 || ok=1
  collect "$1"; cat "$OUT/$1/phase.log" || true
  if [ "$1" = capture ]; then tr -d '\r\0' < "$OUT/capture/phase.log" | grep -qa 'verify exit 0' || { cat "$OUT"/capture/{capture,verify}.txt; exit 1; }
  else cat "$OUT/restore/vm-checks.md"; [ -f "$OUT/restore/ok.txt" ] || exit 1; fi
  exit $ok ;;
esac
