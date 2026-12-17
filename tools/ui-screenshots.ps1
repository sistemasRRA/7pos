# Takes screenshots of 7Pos pages with headless Chrome, to check the design without clicking through it.
# Windows Chrome is driven from PowerShell (WSL cannot reach Chrome's debugging port). Usage, from WSL:
#   1. dotnet run --project src/SevenPos.Web --urls http://localhost:5299
#   2. "/mnt/c/Program Files/Google/Chrome/Application/chrome.exe" --headless=new --remote-debugging-port=9333 \
#        --remote-allow-origins=* --user-data-dir='C:\Windows\Temp\7pos-shot' about:blank &
#   3. powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$(wslpath -w tools/ui-screenshots.ps1)" \
#        -OutDir "$(wslpath -w /tmp/shots)" -Pages cash,tickets
# Logs in with the demo PINs (docs/getting-started.md). Pages are opened inside the app (Blazor.navigateTo):
# a full page load starts a new circuit, which has no session.
param([string]$OutDir, [string[]]$Pages = @('tickets/new','tickets','deliveries','inventory','pay','cash','admin/users'))
# With -File, "-Pages cash,tickets" arrives as one string.
$Pages = $Pages | ForEach-Object { $_ -split ',' } | Where-Object { $_ }
$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5299'
$target = (Invoke-RestMethod -Method Put "http://localhost:9333/json/new?about:blank")
$ws = New-Object System.Net.WebSockets.ClientWebSocket
$ws.Options.KeepAliveInterval = [TimeSpan]::FromSeconds(30)
$ws.ConnectAsync([Uri]$target.webSocketDebuggerUrl, [Threading.CancellationToken]::None).Wait()
$script:id = 0
function Cdp($method, $params = @{}) {
  $script:id++
  $msg = @{ id = $script:id; method = $method; params = $params } | ConvertTo-Json -Depth 10 -Compress
  $bytes = [Text.Encoding]::UTF8.GetBytes($msg)
  $ws.SendAsync([ArraySegment[byte]]::new($bytes), 'Text', $true, [Threading.CancellationToken]::None).Wait()
  while ($true) {
    $sb = New-Object Text.StringBuilder
    do {
      $buf = New-Object byte[] 1048576
      $r = $ws.ReceiveAsync([ArraySegment[byte]]::new($buf), [Threading.CancellationToken]::None).Result
      [void]$sb.Append([Text.Encoding]::UTF8.GetString($buf, 0, $r.Count))
    } while (-not $r.EndOfMessage)
    $o = $sb.ToString() | ConvertFrom-Json
    if ($o.id -eq $script:id) { return $o }
  }
}
function Js($code) { (Cdp 'Runtime.evaluate' @{ expression = "(async()=>{const sleep=ms=>new Promise(r=>setTimeout(r,ms));const click=t=>{const b=[...document.querySelectorAll('button,a')].find(b=>b.textContent.trim()===t);if(b){b.click();return true}return false};$code})()"; awaitPromise = $true; returnByValue = $true }).result.result.value }
function Size($w, $h) { [void](Cdp 'Emulation.setDeviceMetricsOverride' @{ width = $w; height = $h; deviceScaleFactor = 1; mobile = ($w -lt 800) }) }
function Shot($name) { Start-Sleep -Milliseconds 700; $d = (Cdp 'Page.captureScreenshot' @{ format = 'png' }).result.data; [IO.File]::WriteAllBytes((Join-Path $OutDir "$name.png"), [Convert]::FromBase64String($d)) }
function Load($path) { [void](Cdp 'Page.navigate' @{ url = "$base/$path" }); Start-Sleep -Seconds 4 }
function Go($path) { Js "Blazor.navigateTo('/$path'); await sleep(1500); return 1" | Out-Null }
function Login($user, $pin) {
  Load 'login'
  Js "for(let i=0;i<40&&!document.querySelector('button');i++) await sleep(250); await sleep(500); if(document.body.innerText.includes('¿En qué sucursal')){click('Sucursal Demo');await sleep(800)} if(document.body.innerText.includes('Cambiar de usuario')){click('Cambiar de usuario');await sleep(500)} click('$user'); for(let i=0;i<20&&!document.body.innerText.includes('Ingresa tu PIN');i++) await sleep(250); for(const d of '$pin'){click(d);await sleep(150)} await sleep(1500); return location.pathname" | Out-Null
}
Size 1440 900
Login 'Admin' '1234'
foreach ($p in $Pages) { Go $p; Shot ('desktop-' + $p.Replace('/','-')) }
Size 390 844
foreach ($p in $Pages) { Go $p; Shot ('phone-' + $p.Replace('/','-')) }
Js "document.querySelector('.menu-toggle')?.click(); await sleep(500); return 1" | Out-Null; Shot 'phone-menu-open'
Invoke-RestMethod "http://localhost:9333/json/close/$($target.id)" | Out-Null
