. C:\VibeCast\retro-1.98.3\VibeCast\tools\intact.ps1
$d='C:\VibeCast\retro-1.98.3\public'
Confirm-Intact "$d\retro-1.98.3.zip"; Confirm-Intact "$d\retro-1.98.3-update.zip"; 'both zips from GitHub: every file sound'
$o=$null; if([Threading.Mutex]::TryOpenExisting('VibeCast.SingleInstance',[ref]$o)){'a released VibeCast is open'}else{'no released VibeCast is open'}
$w='C:\VibeCast\retro-1.98.3\trial\public'
& C:\VibeCast\retro-1.98.3\trial\run.ps1 -Registry 'https://raw.githubusercontent.com/channelcat2/VibeCast/main/plugins/registry.json' -Work $w -View room -Script 'wait:3000;plugin:add,retro;plugins;plugin:open,retro;wait:9000;Select;wait:20000;where;shot:r3.png;Escape;wait:6000;where;quit'
'======== again'
& C:\VibeCast\retro-1.98.3\trial\run.ps1 -Again -Registry 'https://raw.githubusercontent.com/channelcat2/VibeCast/main/plugins/registry.json' -Work $w -Script 'wait:3000;plugins;plugin:open,retro;wait:9000;Select;wait:12000;home;wait:3000;where;quit'
