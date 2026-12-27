$ErrorActionPreference = 'Stop'
$logDir = Join-Path $env:LOCALAPPDATA 'LTC-LocalAI'
New-Item -ItemType Directory -Path $logDir -Force | Out-Null
$ollama = Join-Path $env:LOCALAPPDATA 'Programs/Ollama/ollama.exe'
$python = (Get-Command python.exe -ErrorAction Stop).Source
$bridge = Join-Path $PSScriptRoot 'dashboard_bridge.py'
$env:OLLAMA_HOST = '127.0.0.1:11434'
$env:OLLAMA_NO_CLOUD = '1'
$env:OLLAMA_ORIGINS = 'chrome-extension://lachbdfpbhgddnfmncfmpccflfoobcji'
# 沿用後台實測的 CPU 推論設定。
$env:CUDA_VISIBLE_DEVICES = '-1'
$env:OLLAMA_VULKAN = '0'
$env:OLLAMA_NUM_PARALLEL = '1'

# 沿用已啟動的 Ollama，或在本機埠空閒時啟動服務。
$deadline = [DateTime]::UtcNow.AddSeconds(60)
$ollamaProcess = $null
while ($true) {
    try {
        $version = Invoke-RestMethod 'http://127.0.0.1:11434/api/version' -TimeoutSec 2
        if ($version.version) { break }
    } catch {
        if (-not $ollamaProcess -and -not (Get-NetTCPConnection -LocalPort 11434 -State Listen -ErrorAction SilentlyContinue)) {
            $ollamaProcess = Start-Process -FilePath $ollama -ArgumentList 'serve' -WindowStyle Hidden -PassThru
        }
    }
    if ([DateTime]::UtcNow -ge $deadline) { throw 'Ollama did not start within 60 seconds.' }
    Start-Sleep -Seconds 2
}

# 前景等待 Python，使工作排程器能偵測服務結束並重新啟動。
& $python -u $bridge 2>&1 | Out-File (Join-Path $logDir 'dashboard-bridge.log') -Append -Encoding utf8
exit 1
