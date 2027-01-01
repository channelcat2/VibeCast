. C:\VibeCast\retro-1.98.3\VibeCast\tools\turn.ps1
. C:\VibeCast\retro-1.98.3\VibeCast\tools\upload.ps1
$t = Get-SignIn
$all = Invoke-GitHub $t 'repos/channelcat2/VibeCast-plugin-retro/releases?per_page=100'
"releases read: $(@($all).Count); drafts: $(@($all | Where-Object draft).Count); v1.98.3: $(@($all | Where-Object tag_name -eq 'v1.98.3').Count)"
$all | Where-Object draft | ForEach-Object { "$($_.tag_name) $($_.created_at)" }
$all | Select-Object -First 3 | ForEach-Object { "$($_.tag_name) draft=$($_.draft)" }
