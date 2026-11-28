$ErrorActionPreference='Stop'
$modelsRoot=Join-Path $PSScriptRoot '../models'
$manifest=Get-Content -LiteralPath (Join-Path $modelsRoot 'manifest.json') -Raw | ConvertFrom-Json
foreach ($entry in $manifest) {
    $target=Join-Path $modelsRoot $entry.file
    if (-not (Test-Path -LiteralPath $target)) {
        if($entry.source -eq 'zip'){
            $archiveFile=Join-Path $modelsRoot '.pose-download.zip'
            try{Invoke-WebRequest -Uri $entry.url -OutFile $archiveFile;$zip=[IO.Compression.ZipFile]::OpenRead($archiveFile);try{$member=$zip.GetEntry($entry.archiveEntry);if(-not $member){throw 'Model archive entry missing'};$inputStream=$member.Open();try{$outputStream=[IO.File]::Create($target);try{$inputStream.CopyTo($outputStream)}finally{$outputStream.Dispose()}}finally{$inputStream.Dispose()}}finally{$zip.Dispose()}}finally{if(Test-Path -LiteralPath $archiveFile){Remove-Item -LiteralPath $archiveFile}}
        }else{
        $sourceFile=if($entry.sourceFile){$entry.sourceFile}else{'onnx/model.onnx'}
        $url=if($entry.source -eq "github-media"){"https://media.githubusercontent.com/media/$($entry.repo)/$($entry.revision)/$sourceFile"}else{"https://huggingface.co/$($entry.repo)/resolve/$($entry.revision)/$sourceFile"}
        Invoke-WebRequest -Uri $url -OutFile $target
        }
    }
    $actual=(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -cne $entry.sha256) { throw "Model integrity mismatch: $($entry.id)" }
    Write-Output "Verified $($entry.id)"
}
