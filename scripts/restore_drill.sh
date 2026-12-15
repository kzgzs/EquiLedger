#!/usr/bin/env bash
# 玄铁栈道 EquiLedger · 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
# 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
# 玄铁栈道 EquiLedger · 1.8.0 备份恢复演练（容灾验收）
# 用途：取最新加密备份 → 校验 SHA-256 → 解密解包 → pg_restore 到临时演练库 → 核对事件数/链头/附件 → 销毁演练库。
# 环境变量：EQUI_BACKUP_PASSPHRASE 必填（与备份同口令，独立保管）；BACKUP_DIR 默认 /backup。
# 用法：bash scripts/restore_drill.sh [备份文件路径]
set -euo pipefail
DIR="${BACKUP_DIR:-/backup}"
BK="${1:-$DIR/$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["file"])' "$DIR/latest.json" 2>/dev/null || ls -1t "$DIR"/equi-backup-*.tar.enc | head -1 | xargs -n1 basename)}"
[ -f "$BK" ] || { echo "[drill] 找不到备份文件：$BK" >&2; exit 1; }
: "${EQUI_BACKUP_PASSPHRASE:?请设置 EQUI_BACKUP_PASSPHRASE}"
if [ -f "$DIR/latest.json" ]; then
  want=$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["sha256"])' "$DIR/latest.json")
  got=$(openssl dgst -sha256 "$BK" | awk '{print $NF}')
  [ "$want" = "$got" ] || { echo "[drill] 备份哈希不符（$got ≠ $want），拒绝恢复" >&2; exit 1; }
fi
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
openssl enc -d -aes-256-cbc -pbkdf2 -iter 200000 -pass env:EQUI_BACKUP_PASSPHRASE -in "$BK" -out "$work/payload.tar"
tar -xf "$work/payload.tar" -C "$work"
[ -f "$work/equiledger.dump" ] || { echo "[drill] 包内缺少 equiledger.dump" >&2; exit 1; }
DRILL="equi_drill_$(date +%s)"
psql -h db -U equi -d postgres -c "CREATE DATABASE $DRILL"
pg_restore -h db -U equi -d "$DRILL" --no-owner --no-privileges "$work/equiledger.dump"
n=$(psql -h db -U equi -d "$DRILL" -tAc "SELECT COUNT(*) FROM events.event_log")
h=$(psql -h db -U equi -d "$DRILL" -tAc "SELECT hash FROM events.event_log ORDER BY seq DESC LIMIT 1")
ev=$([ -d "$work/evidence" ] && find "$work/evidence" -type f | wc -l || echo 0)
echo "[drill] 演练库 $DRILL：事件 $n 条，链头 ${h:0:12}…，附件 $ev 个"
[ "$n" -gt 0 ] || { echo "[drill] 事件数为 0，恢复失败" >&2; psql -h db -U equi -d postgres -c "DROP DATABASE $DRILL WITH (FORCE)"; exit 1; }
psql -h db -U equi -d postgres -c "DROP DATABASE $DRILL WITH (FORCE)"
echo "DRILL_OK"