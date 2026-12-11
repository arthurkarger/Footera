#!/usr/bin/env bash
# Sign only on the GitHub runner, after Unity's build. Never commit the private key.
set -euo pipefail
umask 077
: "${FOOTERA_SIGNING:?Configure the private FOOTERA_SIGNING repository secret}"
input="${1:?Input APK required}"
output="${2:?Output APK required}"
temp="$(mktemp -d "${RUNNER_TEMP:-/tmp}/footera-sign.XXXXXX")"
trap 'rm -rf "$temp"' EXIT
mapfile -t fields < <(printf '%s' "$FOOTERA_SIGNING")
# GitHub's text field may include a trailing blank line after pasting.
while (( ${#fields[@]} > 4 )) && [[ -z "${fields[-1]%
if [[ "${#fields[@]}" -ne 4 ]]; then
  echo "::error::FOOTERA_SIGNING must contain alias, store password, key password, and base64 keystore on four lines."
  exit 1
fi
alias="${fields[0]%$'\r'}"
export FOOTERA_KS_PASS="${fields[1]%$'\r'}"
export FOOTERA_KEY_PASS="${fields[2]%$'\r'}"
encoded="${fields[3]%$'\r'}"
echo "::add-mask::$FOOTERA_KS_PASS"
echo "::add-mask::$FOOTERA_KEY_PASS"
echo "::add-mask::$encoded"
printf '%s' "$encoded" | base64 --decode > "$temp/footera.jks"
sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-}}"
signer="$(find "$sdk/build-tools" -type f -name apksigner | sort -V | tail -n 1)"
test -x "$signer"
mkdir -p "$(dirname "$output")"
"$signer" sign --ks "$temp/footera.jks" --ks-key-alias "$alias" \
  --ks-pass env:FOOTERA_KS_PASS --key-pass env:FOOTERA_KEY_PASS \
  --out "$output" "$input"
unzip -tq "$output"
"$signer" verify --print-certs "$output" > "$temp/cert.txt"
expected="$(keytool -exportcert -alias "$alias" -keystore "$temp/footera.jks" -storepass:env FOOTERA_KS_PASS | sha256sum | cut -d' ' -f1)"
actual="$(sed -n 's/^Signer #1 certificate SHA-256 digest: //p' "$temp/cert.txt")"
if [[ -z "$actual" || "$actual" != "$expected" ]]; then
  echo "::error::APK signing certificate does not match the configured keystore."
  exit 1
fi
echo "APK verified; certificate SHA-256: $actual"
if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then
  echo "APK signing certificate SHA-256: $actual" >> "$GITHUB_STEP_SUMMARY"
fi
\r'}" ]]; do
  unset 'fields[-1]'
done
if [[ "${#fields[@]}" -ne 4 ]]; then
  echo "::error::FOOTERA_SIGNING must contain alias, store password, key password, and base64 keystore on four lines."
  exit 1
fi
alias="${fields[0]%$'\r'}"
export FOOTERA_KS_PASS="${fields[1]%$'\r'}"
export FOOTERA_KEY_PASS="${fields[2]%$'\r'}"
encoded="${fields[3]%$'\r'}"
echo "::add-mask::$FOOTERA_KS_PASS"
echo "::add-mask::$FOOTERA_KEY_PASS"
echo "::add-mask::$encoded"
printf '%s' "$encoded" | base64 --decode > "$temp/footera.jks"
sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-}}"
signer="$(find "$sdk/build-tools" -type f -name apksigner | sort -V | tail -n 1)"
test -x "$signer"
mkdir -p "$(dirname "$output")"
"$signer" sign --ks "$temp/footera.jks" --ks-key-alias "$alias" \
  --ks-pass env:FOOTERA_KS_PASS --key-pass env:FOOTERA_KEY_PASS \
  --out "$output" "$input"
unzip -tq "$output"
"$signer" verify --print-certs "$output" > "$temp/cert.txt"
expected="$(keytool -exportcert -alias "$alias" -keystore "$temp/footera.jks" -storepass:env FOOTERA_KS_PASS | sha256sum | cut -d' ' -f1)"
actual="$(sed -n 's/^Signer #1 certificate SHA-256 digest: //p' "$temp/cert.txt")"
if [[ -z "$actual" || "$actual" != "$expected" ]]; then
  echo "::error::APK signing certificate does not match the configured keystore."
  exit 1
fi
echo "APK verified; certificate SHA-256: $actual"
if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then
  echo "APK signing certificate SHA-256: $actual" >> "$GITHUB_STEP_SUMMARY"
fi
