param([string]$Sdk = $env:ANDROID_HOME, [string]$BuildTools = "36.0.0")
$ErrorActionPreference = 'Stop'
$tools = Join-Path $Sdk "build-tools/$BuildTools"
$android = Join-Path $Sdk "platforms/android-36/android.jar"
$out = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../artifacts/companion'))
$work = Join-Path $out ([guid]::NewGuid().ToString('N'))
$classes = Join-Path $work 'classes'
$dex = Join-Path $work 'dex'
New-Item -ItemType Directory -Path $classes,$dex -Force | Out-Null
function Invoke-DeckBuildStep {
    $exe, $arguments = $args
    & $exe @arguments
    if ($LASTEXITCODE) { throw "$exe exited with $LASTEXITCODE" }
}
Invoke-DeckBuildStep javac -encoding UTF-8 --release 11 -classpath $android -d $classes "$PSScriptRoot/DeckActivity.java" "$PSScriptRoot/DeckFrame.java"
Invoke-DeckBuildStep jar cf "$work/app.jar" -C $classes .
Invoke-DeckBuildStep "$tools/d8.bat" --min-api 26 --lib $android --output $dex "$work/app.jar"
Invoke-DeckBuildStep "$tools/aapt2.exe" link -I $android --manifest "$PSScriptRoot/AndroidManifest.xml" -o "$work/app.apk"
Invoke-DeckBuildStep jar uf "$work/app.apk" -C $dex classes.dex
Invoke-DeckBuildStep "$tools/zipalign.exe" -f 4 "$work/app.apk" "$work/aligned.apk"
$key = Join-Path $out 'debug.p12'
if (!(Test-Path -LiteralPath $key)) {
    Invoke-DeckBuildStep keytool -genkeypair -keystore $key -storepass android -alias deckdebug -keyalg RSA -keysize 2048 -validity 3650 -dname 'CN=JUS Deck Debug'
}
$apk = Join-Path $out 'JUS-Deck-debug.apk'
Invoke-DeckBuildStep "$tools/apksigner.bat" sign --ks $key --ks-pass pass:android --out $apk "$work/aligned.apk"
Invoke-DeckBuildStep "$tools/apksigner.bat" verify $apk
Write-Output "Verified $apk"
