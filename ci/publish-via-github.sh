#!/usr/bin/env bash
# Copy to a Thing repository as ci/publish-via-github.sh.
set +x
set -euo pipefail
umask 077

: "${CI_PROJECT_DIR:?GitLab project directory is required}"
: "${CFET_PUBLISH_REPOSITORY:?Set the group repository variable}"
: "${CFET_PUBLISH_BRANCH:?Set the group branch variable}"
: "${CFET_PUBLISH_SSH_KEY:?Set a File variable containing the deploy private key}"
[[ -f "$CFET_PUBLISH_SSH_KEY" ]] || { echo 'SSH key must be a GitLab File variable'; exit 1; }
for tool in git ssh python3; do command -v "$tool" >/dev/null || { echo "Missing tool: $tool"; exit 1; }; done
python3 -c 'import sys; assert sys.version_info >= (3, 8), "Python 3.8+ is required"'

task_dir=$(mktemp -d)
trap 'rm -rf -- "$task_dir"' EXIT
python3 -c 'import pathlib,sys; key=pathlib.Path(sys.argv[1]).read_text().replace("\r", "").rstrip("\n")+"\n"; pathlib.Path(sys.argv[2]).write_bytes(key.encode("utf-8"))' "$CFET_PUBLISH_SSH_KEY" "$task_dir/key"
chmod 600 "$task_dir/key"
# Pinned GitHub host key from the official fingerprint documentation.
printf '%s\n' 'github.com,[ssh.github.com]:443 ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIOMqqnkVzrm0SdG6UOoqKLsabgH5C9okWi0dh2l9GKJl' > "$task_dir/known_hosts"
export CFET_SSH_PRIVATE_KEY="$task_dir/key"
export CFET_SSH_KNOWN_HOSTS="$task_dir/known_hosts"
cat > "$task_dir/ssh" <<'SSH'
#!/usr/bin/env bash
exec ssh -i "$CFET_SSH_PRIVATE_KEY" -o IdentitiesOnly=yes -o BatchMode=yes -o ConnectTimeout=15 -o ServerAliveInterval=15 -o ServerAliveCountMax=3 -o StrictHostKeyChecking=yes -o "UserKnownHostsFile=$CFET_SSH_KNOWN_HOSTS" "$@"
SSH
chmod 700 "$task_dir/ssh"
export GIT_SSH="$task_dir/ssh"
unset GIT_SSH_COMMAND
export GIT_TERMINAL_PROMPT=0
publisher_dir=''
for attempt in 1 2 3; do
  candidate="$task_dir/publisher-$attempt"
  if git clone --depth 1 --single-branch --branch "$CFET_PUBLISH_BRANCH" "$CFET_PUBLISH_REPOSITORY" "$candidate"; then
    publisher_dir="$candidate"
    break
  fi
  echo "Publisher clone failed (attempt $attempt/3)"
  sleep 5
done
[[ -n "$publisher_dir" ]] || { echo 'Cannot reach publisher; check deploy key and GitHub connectivity'; exit 1; }
python3 "$publisher_dir/scripts/publisher.py" submit --packages "$CI_PROJECT_DIR/artifacts" --wait-seconds 1800
