
$r='C:/VibeCast/retro-1.98.3/checked/registry.json'; $w='C:\VibeCast\retro-1.98.3\trial\d'
& C:\VibeCast\retro-1.98.3\trial\run.ps1 -Registry $r -Work $w -View room -Script 'wait:3000;plugin:add,retro;plugins;plugin:open,retro;wait:8000;where;shot:r1.png;Select;wait:4000;where;shot:r2.png;wait:16000;where;shot:r3.png;Escape;wait:1000;shot:r4.png;wait:6000;where;shot:r5.png;quit'
'======== again'
& C:\VibeCast\retro-1.98.3\trial\run.ps1 -Again -Registry $r -Work $w -Script 'wait:3000;plugins;plugin:open,retro;wait:8000;Select;wait:18000;where;shot:s3.png;home;wait:3000;where;quit'
