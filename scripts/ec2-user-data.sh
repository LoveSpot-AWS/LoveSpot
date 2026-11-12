#!/bin/bash
# User data cho máy EC2 staging (Ubuntu 26.04, chạy một lần bằng root khi máy khởi động lần đầu).
# Cài Docker, compose, buildx, git từ kho Ubuntu; tạo swap 2 GB; tạo sẵn deploy key chỉ đọc cho user ubuntu.
# Không clone repo, không tạo .env.staging: hai bước đó làm tay theo docs/deploy-staging.md (cần thêm deploy key trên GitHub trước).
# Nhật ký: /var/log/cloud-init-output.log
set -euxo pipefail

export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y docker.io docker-compose-v2 docker-buildx git openssl curl
systemctl enable --now docker
usermod -aG docker ubuntu

# Swap 2 GB: build image .NET và Vite trên t3.medium (4 GB RAM) cùng lúc PostgreSQL đang chạy.
if [ ! -f /swapfile ]; then
  fallocate -l 2G /swapfile
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

# Deploy key (ed25519, không passphrase) để clone repo riêng tư LoveSpot-AWS/LoveSpot.
# Khóa công khai: /home/ubuntu/.ssh/lovespot_deploy.pub, thêm vào GitHub dạng deploy key chỉ đọc.
sudo -u ubuntu bash <<'EOF'
set -eu
mkdir -p ~/.ssh && chmod 700 ~/.ssh
[ -f ~/.ssh/lovespot_deploy ] || ssh-keygen -t ed25519 -N "" -C "lovespot-staging-deploy" -f ~/.ssh/lovespot_deploy
grep -q "lovespot_deploy" ~/.ssh/config 2>/dev/null || cat >> ~/.ssh/config <<'CFG'
Host github.com
  IdentityFile ~/.ssh/lovespot_deploy
  IdentitiesOnly yes
CFG
chmod 600 ~/.ssh/config
ssh-keyscan -t ed25519 github.com >> ~/.ssh/known_hosts 2>/dev/null
EOF
