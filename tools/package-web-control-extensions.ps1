param(
    [Parameter(Mandatory = $true)]
    [string] $Version,

    [Parameter(Mandatory = $true)]
    [string] $PrivateKeyPem,

    [Parameter(Mandatory = $true)]
    [string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$extensionId = 'pglffajoflcklgihjckegkbmahfieclh'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$sourceRoot = Join-Path $root 'src\web-extension'
$stageRoot = Join-Path $env:RUNNER_TEMP 'web-control-extension-stage'
$chromiumStage = Join-Path $stageRoot 'chromium'
$firefoxStage = Join-Path $stageRoot 'firefox'

Remove-Item -LiteralPath $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $chromiumStage,$firefoxStage,$OutputDirectory | Out-Null

function Copy-VersionedExtension {
    param([string] $Source,[string] $Destination)

    Copy-Item -LiteralPath (Join-Path $Source '*') -Destination $Destination -Recurse -Force
    $manifestPath = Join-Path $Destination 'manifest.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $manifest.version = $Version
    $manifest | ConvertTo-Json -Depth 20 -Compress | Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM
}

Copy-VersionedExtension (Join-Path $sourceRoot 'chromium') $chromiumStage
Copy-VersionedExtension (Join-Path $sourceRoot 'firefox') $firefoxStage

function Join-Bytes {
    param([byte[][]] $Parts)
    $result = [System.Collections.Generic.List[byte]]::new()
    foreach ($part in $Parts) {
        if ($null -ne $part -and $part.Length -gt 0) {
            $result.AddRange($part)
        }
    }
    return $result.ToArray()
}

function Encode-Varint {
    param([UInt64] $Value)
    $bytes = [System.Collections.Generic.List[byte]]::new()
    do {
        $current = [byte]($Value -band 0x7f)
        $Value = $Value -shr 7
        if ($Value -gt 0) { $current = $current -bor 0x80 }
        $bytes.Add($current)
    } while ($Value -gt 0)
    return $bytes.ToArray()
}

function Encode-BytesField {
    param([UInt64] $FieldNumber,[byte[]] $Value)
    return Join-Bytes @(
        (Encode-Varint (($FieldNumber -shl 3) -bor 2)),
        (Encode-Varint ([UInt64]$Value.Length)),
        $Value
    )
}

$zipPath = Join-Path $stageRoot 'iwebit-webcontrol-chromium.zip'
Compress-Archive -Path (Join-Path $chromiumStage '*') -DestinationPath $zipPath -CompressionLevel Optimal -Force
$zipBytes = [IO.File]::ReadAllBytes($zipPath)

$rsa = [Security.Cryptography.RSA]::Create()
try {
    $rsa.ImportFromPem($PrivateKeyPem)
    $publicKey = $rsa.ExportSubjectPublicKeyInfo()
    $crxIdBytes = [Security.Cryptography.SHA256]::HashData($publicKey)[0..15]
    $signedData = Encode-BytesField 1 $crxIdBytes

    $signatureInput = Join-Bytes @(
        [Text.Encoding]::UTF8.GetBytes(("CRX3 SignedData" + [char]0)),
        [BitConverter]::GetBytes([UInt32]$signedData.Length),
        $signedData,
        $zipBytes
    )
    $signature = $rsa.SignData(
        $signatureInput,
        [Security.Cryptography.HashAlgorithmName]::SHA256,
        [Security.Cryptography.RSASignaturePadding]::Pkcs1)

    $proof = Join-Bytes @(
        (Encode-BytesField 1 $publicKey),
        (Encode-BytesField 2 $signature)
    )
    $header = Join-Bytes @(
        (Encode-BytesField 2 $proof),
        (Encode-BytesField 10000 $signedData)
    )

    $crx = Join-Bytes @(
        [Text.Encoding]::ASCII.GetBytes('Cr24'),
        [BitConverter]::GetBytes([UInt32]3),
        [BitConverter]::GetBytes([UInt32]$header.Length),
        $header,
        $zipBytes
    )
    [IO.File]::WriteAllBytes((Join-Path $OutputDirectory 'iwebit-webcontrol-chromium.crx'), $crx)
}
finally {
    $rsa.Dispose()
}

$xpiPath = Join-Path $OutputDirectory 'iwebit-webcontrol-firefox.xpi'
Compress-Archive -Path (Join-Path $firefoxStage '*') -DestinationPath $xpiPath -CompressionLevel Optimal -Force

$updateXml = @"
<?xml version="1.0" encoding="UTF-8"?>
<gupdate xmlns="http://www.google.com/update2/response">
  <app appid="$extensionId">
    <updatecheck codebase="https://agent.iwebit.app/browser/extensions/chromium/iwebit-webcontrol-chromium.crx" version="$Version" />
  </app>
</gupdate>
"@
$updateXml | Set-Content -LiteralPath (Join-Path $OutputDirectory 'updates.xml') -Encoding utf8NoBOM

$extensionId | Set-Content -LiteralPath (Join-Path $OutputDirectory 'extension-id.txt') -Encoding ascii
