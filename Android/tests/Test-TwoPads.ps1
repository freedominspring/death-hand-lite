# Runs only inside the disposable offline guest created by Test-Emulator.ps1.
# Uses Android's uinput JSON protocol. The OS issues independent device IDs.
function Test-TwoPads([switch]$MenuSectionsOnly) {
    $info=[Diagnostics.ProcessStartInfo]::new($adb)
    foreach($arg in '-s',$serial,'shell','-T','uinput','-'){$info.ArgumentList.Add($arg)}
    $info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardInput=$true
    $proc=[Diagnostics.Process]::Start($info)
    function SendPad($obj){$proc.StandardInput.WriteLine(($obj|ConvertTo-Json -Depth 8 -Compress));$proc.StandardInput.Flush()}
    function RegisterPair([int[]]$order=@(1,2)) {
        foreach($id in $order){
            SendPad ([ordered]@{id=$id;command='register';name="Lite test controller $id";vid=0x1234;pid=(0x7300+$id);bus='usb';
                configuration=@([ordered]@{type=100;data=@(1,3)},[ordered]@{type=101;data=@(304,305,307,308,310,311,312,313,314,315,317,318)},[ordered]@{type=103;data=@(0,1,2,5,16,17)});
                abs_info=@(foreach($axis in 0,1,2,5,16,17){$max=if($axis -lt 16){32767}else{1};[ordered]@{code=$axis;info=@{minimum=(-$max);maximum=$max;flat=0;value=0}}})})
        }
        Start-Sleep -Seconds 2
    }
    try{
        RegisterPair
        function OpenJumpBinding($press){
            for($step=0;$step -lt 20;$step++){
                $focused=(Dump 'binding-focus').SelectSingleNode('//node[@focused="true" and @class="android.widget.Button"]')
                if($focused -and $focused.GetAttribute('text').StartsWith('Jump / skip replay')){& $press 304;return}
                SendPad @{id=1;command='inject';events=@(3,17,1,0,0,0)}
                Start-Sleep -Milliseconds 110
                SendPad @{id=1;command='inject';events=@(3,17,0,0,0,0)}
            }
            throw 'No gamepad focus on Jump / skip replay'
        }
        if($MenuSectionsOnly){
            function Key($code){
                SendPad @{id=1;command='inject';events=@(1,$code,1,0,0,0,1,$code,0,0,0,0)}
                Start-Sleep -Milliseconds 260
            }
            function FocusRow($prefix){
                for($i=0;$i -lt 20;$i++){
                    $item=(Dump 'section-focus').SelectSingleNode('//node[@focused="true" and @class="android.widget.Button"]')
                    if($item -and $item.GetAttribute('text').StartsWith($prefix)){return}
                    SendPad @{id=1;command='inject';events=@(3,17,1,0,0,0)}
                    Start-Sleep -Milliseconds 110
                    SendPad @{id=1;command='inject';events=@(3,17,0,0,0,0)}
                }
                throw "No gamepad focus on $prefix"
            }
            # Never automatically run fixture navigation against a real user's profile.
            if(!(Dump 'section-play').SelectNodes('//node[@text="Operations"]').Count){throw 'Expected disposable guest main menu'}
            Snap '01-main'
            foreach($section in 'split','farm','records','profiles','settings'){
                Key 311
                $tree=Dump "section-$section"
                switch($section){
                    'split' {if(!$tree.SelectNodes('//node[@text="PLAYER 2"]').Count){throw 'Missing split seat details'}}
                    'farm' {if(!$tree.SelectNodes('//node[@text="Mining Farm"]').Count -or !$tree.SelectNodes('//node[@text="Player market"]').Count){throw 'Farm view is not ready for capture'}}
                    'profiles' {
                        if(!$tree.SelectNodes('//node[contains(@text,"career kills")]').Count){throw 'Missing public career summary'}
                        FocusRow 'Character: Field Medic';Key 304
                        if(!(Dump 'section-character').SelectNodes('//node[contains(@text,"Field Medic") and contains(@text,"Selected")]').Count){throw 'Controller failed to select operator'}
                    }
                    'settings' {if(!$tree.SelectNodes('//node[starts-with(@text,"World resolution")]').Count){throw 'Missing Settings'}}
                }
                Snap "menu-$section"
                if($section -eq 'farm'){Snap '01-farm'}
            }
            Key 311;Key 308
            if(!(Dump 'section-shortcut').SelectNodes('//node[contains(@text,"Vertical sensitivity")]').Count){throw 'Controls shortcut failed'}
            OpenJumpBinding ${function:Key}
            if(!(Dump 'jump-picker').SelectNodes('//node[@text="Jump / skip replay"]').Count){throw 'Cannot open Jump picker'}
            SendPad @{id=1;command='inject';events=@(3,17,1,0,0,0)};Start-Sleep -Milliseconds 160
            SendPad @{id=1;command='inject';events=@(3,17,0,0,0,0)};Key 304
            if(!(Dump 'jump-assigned').SelectNodes('//node[starts-with(@text,"Jump / skip replay") and contains(@text,"B")]').Count){throw 'Could not bind Jump to B'}
            Key 304
            SendPad @{id=1;command='inject';events=@(3,17,-1,0,0,0)};Start-Sleep -Milliseconds 160
            SendPad @{id=1;command='inject';events=@(3,17,0,0,0,0)};Key 304
            if(!(Dump 'jump-restored').SelectNodes('//node[starts-with(@text,"Jump / skip replay") and contains(@text,"A")]').Count){throw 'Could not restore Jump to A'}
            Key 305
            if(!(Dump 'section-return').SelectNodes('//node[@text="Operations"]').Count){throw 'B did not return to Play'}
            return
        }
        # Bunker solo deathmatch must stay playable on a hotplug. Touch remains opt-in.
        Choose 'Show touch'
        Adb @('shell','input','keyevent','3')
        Adb @('shell','am','start','-W','-n',"$app/.MainActivity")
        Start-Sleep -Seconds 1
        if(!(Dump 'pad-resume-touch-choice').SelectNodes('//node[starts-with(translate(@text,"ABCDEFGHIJKLMNOPQRSTUVWXYZ","abcdefghijklmnopqrstuvwxyz"),"hide touch")]').Count){throw 'Manual touch choice lost on foregrounding with pads connected.'}
        Choose 'Hide touch'
        Adb @('shell','input','keyevent','111')
        Choose 'Main menu'
        if(!(Dump 'pad-main').SelectNodes('//node[@text="Achievements"]').Count){throw 'Expected main menu before controller checks.'}
        function PadKey($code){
            SendPad @{id=1;command='inject';events=@(1,$code,1,0,0,0,1,$code,0,0,0,0)}
            Start-Sleep -Milliseconds 180
        }
        function PadAxis($axis,$value){
            SendPad @{id=1;command='inject';events=@(3,$axis,$value,0,0,0)}
            Start-Sleep -Milliseconds 200
            SendPad @{id=1;command='inject';events=@(3,$axis,0,0,0,0)}
            Start-Sleep -Milliseconds 120
        }
        # One non-neutral axis report, no simulated keyboard repeat.
        $startRow=(Dump 'hold-start').SelectSingleNode('//node[@focused="true" and @class="android.widget.Button"]').GetAttribute('text')
        $rail=Dump 'pad-footer'
        foreach($hint in 'A: Select','B: Back','LT/RT: Sections','RS: Details','Y: Controls','X: Status'){
            if(!$rail.SelectNodes("//node[@content-desc='$hint']").Count){throw "Missing controller prompt: $hint"}
        }
        SendPad @{id=1;command='inject';events=@(3,1,32000,0,0,0)}
        Start-Sleep -Milliseconds 870
        SendPad @{id=1;command='inject';events=@(3,1,0,0,0,0)}
        $held=(Dump 'hold-stop')
        $focus=$held.SelectSingleNode('//node[@focused="true" and @class="android.widget.Button"]').GetAttribute('text')
        if($startRow -eq 'Horde Survival' -and $focus -notin 'Deathmatch','Bot Setup','Mining farm'){throw "Unexpected held-stick selection: $focus"}
        if($focus -eq $startRow){throw 'Held stick failed to navigate.'}
        if((Dump 'hold-stop-confirm').SelectSingleNode('//node[@focused="true" and @class="android.widget.Button"]').GetAttribute('text') -ne $focus){throw 'Menu continued moving after centering the stick.'}
        PadKey 310
        PadKey 311
        PadAxis 1 30000
        $expectedFocus=(Dump 'pad-before-shortcut').SelectSingleNode('//node[@class="android.widget.Button" and @focused="true"]').GetAttribute('text')
        PadKey 308
        if(!(Dump 'pad-play-controls').SelectNodes('//node[contains(@text,"Vertical sensitivity")]').Count){throw 'Y did not open Controls from Play.'}
        PadKey 305
        if((Dump 'pad-controls-return').SelectSingleNode('//node[@class="android.widget.Button" and @focused="true"]').GetAttribute('text') -ne $expectedFocus){throw 'Back lost the selected Play row.'}
        PadKey 307
        if(!(Dump 'pad-status').SelectNodes('//node[@text="Status"]').Count){throw 'X did not open Status.'}
        PadKey 307
        if((Dump 'pad-status-return').SelectSingleNode('//node[@class="android.widget.Button" and @focused="true"]').GetAttribute('text') -ne $expectedFocus){throw 'X failed to close Status and preserve focus.'}
        PadKey 310 # Play -> Settings
        if(!(Dump 'pad-lb').SelectNodes('//node[starts-with(@text,"World resolution")]').Count){throw 'Left bumper did not select Settings.'}
        Snap 'menu-settings'
        PadKey 304 # Controller layout
        if(!(Dump 'pad-settings').SelectNodes('//node[contains(@text,"Vertical sensitivity")]').Count){throw 'Controller could not enter layout.'}
        # Pass the seat and axis settings, change Jump from A to B, then restore it.
        OpenJumpBinding ${function:PadKey}
        if(!(Dump 'pad-jump-row').SelectNodes('//node[@text="Jump / skip replay"]').Count){throw 'Jump binding picker did not open.'}
        PadAxis 1 32000
        PadKey 304
        if(!(Dump 'pad-jump-bound').SelectNodes('//node[starts-with(@text,"Jump / skip replay") and contains(@text,"B")]').Count){throw 'Binding swap did not apply.'}
        PadKey 304
        PadAxis 1 -32000
        PadKey 304
        if(!(Dump 'pad-jump-restored').SelectNodes('//node[starts-with(@text,"Jump / skip replay") and contains(@text,"A")]').Count){throw 'Could not restore binding.'}
        PadKey 305 # Back -> Settings
        if(!(Dump 'pad-back').SelectNodes('//node[starts-with(@text,"World resolution")]').Count){throw 'Could not back out of Controls.'}
        PadKey 311 # Play
        if(!(Dump 'pad-play').SelectNodes('//node[@text="Achievements"]').Count){throw 'Could not return to Play.'}
        PadKey 312
        if(!(Dump 'pad-lt').SelectNodes('//node[starts-with(@text,"World resolution")]').Count){throw 'LT did not select Settings.'}
        PadKey 313
        if(!(Dump 'pad-rt').SelectNodes('//node[@text="Achievements"]').Count){throw 'RT did not return to Play.'}
        PadKey 311
        PadKey 311 # Farm
        if(!(Dump 'pad-farm').SelectNodes('//node[@text="Player market"]').Count){throw 'Controller did not reach farm.'}
        Snap 'menu-farm'
        if(!(Dump 'farm-overview').SelectNodes('//node[contains(@text,"Next block reward:")]').Count){throw 'Missing eligible-reward summary'}
        if(!(Dump 'farm-fee-share').SelectNodes('//node[starts-with(@text,"Your estimated next fee share:")]').Count){throw 'Farm has no individual pending-fee estimate'}
        # Focus the actual action, not a copy in the detail pane.
        function SelectRow($label){
            $direction=1;$previous=$null
            for($step=0;$step -lt 96;$step++){
                $t=Dump 'pad-focus'
                $visible=@($t.SelectNodes('//node[@class="android.widget.ScrollView"][1]//node[@class="android.widget.Button"]'))
                $index=-1;$target=-1
                for($i=0;$i -lt $visible.Count;$i++){
                    if($visible[$i].GetAttribute('focused') -eq 'true'){$index=$i}
                    if($target -lt 0 -and $visible[$i].GetAttribute('text').StartsWith($label,[StringComparison]::OrdinalIgnoreCase)){$target=$i}
                }
                if($index -ge 0 -and $target -ge 0){
                    if($index -eq $target){PadKey 304;return}
                    for($i=0;$i -lt [Math]::Abs($target-$index);$i++){PadAxis 1 ([Math]::Sign($target-$index)*32000)}
                    continue
                }
                $focus=if($index -ge 0){$visible[$index].GetAttribute('text')}else{''}
                if($focus -and $focus -eq $previous){$direction=-$direction}
                $previous=$focus
                PadAxis 1 ($direction*32000)
            }
            throw "Could not focus $label"
        }
        PadKey 310
        PadKey 310
        PadKey 310
        PadKey 308
        SelectRow 'Keyboard bindings'
        PadKey 304
        if(!(Dump 'keyboard-choice').SelectNodes('//node[@text="Move forward: choose a key"]').Count){throw 'Controller could not open solo keyboard binding'}
        PadAxis 1 32000
        PadKey 304
        if(!(Dump 'keyboard-changed').SelectNodes('//node[starts-with(@text,"Move forward") and contains(@text,"X")]').Count){throw 'Controller did not change W to X'}
        PadKey 304
        PadAxis 1 -32000
        PadKey 304
        if(!(Dump 'keyboard-restored').SelectNodes('//node[starts-with(@text,"Move forward") and contains(@text,"W")]').Count){throw 'Controller did not restore W'}
        PadKey 305
        PadKey 305
        SelectRow 'Menu text size'
        if(!(Dump 'pad-menu-scale').SelectNodes('//node[starts-with(@text,"Menu text size") and contains(@text,"105%")]').Count){throw 'Menu text did not enlarge.'}
        PadAxis 0 -32000
        if(!(Dump 'pad-size-left').SelectNodes('//node[@focused="true" and starts-with(@text,"Menu text size") and contains(@text,"100%")]').Count){throw 'Left failed to lower the selected value.'}
        PadAxis 0 32000
        if(!(Dump 'pad-size-right').SelectNodes('//node[@focused="true" and starts-with(@text,"Menu text size") and contains(@text,"105%")]').Count){throw 'Right failed to raise the selected value.'}
        SelectRow 'Controller hints'
        $promptSelector='//node[@content-desc="A: Select" or @content-desc="B: Back" or @content-desc="LT/RT: Sections" or @content-desc="RS: Details" or @content-desc="Y: Controls" or @content-desc="X: Status"]'
        if((Dump 'pad-hints-off').SelectNodes($promptSelector).Count -ne 0){throw 'Controller prompts remained visible with hints off.'}
        SelectRow 'Controller hints'
        if((Dump 'pad-hints-on').SelectNodes($promptSelector).Count -ne 6){throw 'Not all six controller prompts were restored.'}
        SelectRow 'FPS cap'
        if(!(Dump 'pad-fps').SelectNodes('//node[starts-with(@text,"FPS cap") and contains(@text,"90 FPS")]').Count){throw 'Frame cap did not advance.'}
        SelectRow 'How to Play'
        if(!(Dump 'pad-help').SelectNodes('//node[@text="Quick Start"]').Count){throw 'Help index missing.'}
        PadKey 304
        if(!(Dump 'pad-quick-start').SelectNodes('//node[contains(@text,"two controllers")]').Count){throw 'Help page did not open.'}
        PadKey 305
        if(!(Dump 'pad-help-back').SelectNodes('//node[@text="Movement & View"]').Count){throw 'Help Back did not return to topic index.'}
        PadKey 305
        SelectRow 'Split quality'
        if(!(Dump 'pad-split-quality').SelectNodes('//node[starts-with(@text,"Split quality") and contains(@text,"Quality")]').Count){throw 'Split quality preset not applied.'}
        SelectRow 'Reduce motion'
        if(!(Dump 'pad-reduce-motion').SelectNodes('//node[starts-with(@text,"Reduce motion") and contains(@text,"On")]').Count){throw 'Motion setting did not apply.'}
        SelectRow 'Credits'
        if(!(Dump 'pad-credits').SelectNodes('//node[contains(@text,"MelodiumHouse.com")]').Count){throw 'Credits missing.'}
        PadKey 305
        if(!(Dump 'pad-credits-back').SelectNodes('//node[@class="android.widget.Button" and @focused="true" and @text="Credits"]').Count){throw 'Back did not restore settings focus.'}
        PadKey 311
        PadKey 311
        PadKey 311
        if($CareerCheck){
            SelectRow 'My cards'
            SelectRow 'Pink Pistol'
            PadKey 304
            if(!(Dump 'pad-card-actions').SelectNodes('//node[@text="Send to profile"]').Count){throw 'Serial actions missing.'}
            PadKey 304
            SelectRow 'Pink Pistol'
            if(!(Dump 'pad-card-equipped').SelectNodes('//node[contains(@text,"Equipped")]').Count){throw 'Serial not equipped.'}
            PadKey 305
            PadKey 305
            SelectRow 'Farm ledger'
            SelectRow 'Older transactions'
            SelectRow 'Transaction #'
            if(!(Dump 'pad-ledger-entry').SelectNodes('//node[contains(@text,"QA menu record")]').Count){throw 'Could not read older ledger entry.'}
            PadKey 305
            PadKey 305
            SelectRow 'Activate bot farm crew'
            SelectRow 'Buy miners'
            if(!(Dump 'pad-shop').SelectNodes('//node[contains(@text,"Hand-Crank Miner")]').Count){throw 'Miner shop did not open.'}
            PadKey 304
            SelectRow 'My Miners'
            SelectRow 'Hand-Crank Miner'
            if(!(Dump 'pad-miner-actions').SelectNodes('//node[@text="List for GOLD"]').Count){throw 'Owned miner has no actions.'}
            PadKey 304
            if(!(Dump 'pad-price-ready').SelectNodes('//node[@class="android.widget.EditText"]').Count){throw 'No price input.'}
            # Price pad starts on 1; submit without Android keyboard.
            PadKey 304
            PadKey 315
            if(!(Dump 'pad-listed').SelectNodes('//node[contains(@text,"Listed: 1 GOLD")]').Count){throw 'Miner not listed for 1 GOLD.'}
            SelectRow 'Hand-Crank Miner'
            if(!(Dump 'pad-withdraw').SelectNodes('//node[@text="Withdraw listing?"]').Count){throw 'Withdraw confirmation missing.'}
            PadKey 305
            if(!(Dump 'pad-withdraw-cancelled').SelectNodes('//node[contains(@text,"Listed: 1 GOLD")]').Count){throw 'Cancelling withdrawal removed the listing.'}
            SelectRow 'Hand-Crank Miner'
            $confirmation=Dump 'pad-withdraw-focus'
            if(!$confirmation.SelectNodes('//node[@class="android.widget.Button" and @focused="true" and @text="CONFIRM"]').Count){throw 'Withdrawal confirm is not focused.'}
            PadKey 304
            $withdrawn=Dump 'pad-withdraw-complete'
            if(!$withdrawn.SelectNodes('//node[starts-with(@text,"Hand-Crank Miner") and contains(@text,"power")]').Count -or $withdrawn.SelectNodes('//node[contains(@text,"Listed: 1 GOLD")]').Count){throw 'Withdrawal did not return the miner to unlisted inventory.'}
            PadKey 305
        }
        SelectRow 'Player market'
        if(!(Dump 'pad-market').SelectNodes('//node[@text="Player Market"]').Count){throw 'Controller did not enter market.'}
        PadKey 305
        PadKey 311 # Records
        if(!(Dump 'pad-records').SelectNodes('//node[@text="Find Player"]').Count){throw 'Controller did not reach records.'}
        Snap 'menu-records'
        if(!(Dump 'records-overview').SelectNodes('//node[contains(@text,"total score") and contains(@text,"kills")]').Count){throw 'Missing filtered totals'}
        if(!(Dump 'records-ranked-detail').SelectNodes('//node[@class="android.widget.TextView" and contains(@text,"LV ") and contains(@text,"Best ") and contains(@text,"Runs ")]').Count){throw 'Player detail is missing from the standings'}
        foreach($metric in 'Total kills','Best wave','Matches played','Career XP'){
            SelectRow 'Rank by'
            $rank=Dump ('pad-rank-'+$metric.Replace(' ','-'))
            if(!$rank.SelectNodes("//node[starts-with(@text,'Rank by') and contains(@text,'$metric')]").Count){throw "Rank selector did not reach $metric"}
        }
        SelectRow 'Period'
        $weekly=Dump 'pad-weekly'
        if(!$weekly.SelectNodes('//node[contains(@text,"Last 7 days")]').Count){throw 'Period selector failed.'}
        if(!$weekly.SelectNodes('//node[starts-with(@text,"Rank by") and contains(@text,"Total score")]').Count){throw 'Weekly rankings kept an all-time XP metric.'}
        SelectRow '1.'
        $record=Dump 'pad-record'
        if(!$record.SelectNodes('//node[@text="Career Record"]').Count){throw 'Could not open ranked career record.'}
        if(!$record.SelectNodes('//node[starts-with(@text,"Career ") and contains(@text,"matches") and contains(@text,"deaths")]').Count){throw 'Public career totals missing.'}
        if($CareerCheck){
            SelectRow 'Older runs'
            SelectRow 'Run 11 '
            if(!(Dump 'pad-run-detail').SelectNodes('//node[contains(@text,"points left")]').Count){throw 'Older run detail missing.'}
            PadKey 305
        }
        PadKey 305
        PadKey 311 # Profiles
        if(!(Dump 'pad-profiles').SelectNodes('//node[starts-with(@text,"Player 1  ")]').Count){throw 'Controller did not reach profiles.'}
        Snap 'menu-profiles'
        if(!(Dump 'public-summary').SelectNodes('//node[contains(@text,"career kills")]').Count){throw 'Profile is missing career totals.'}
        SelectRow 'Character: Field Medic'
        if(!(Dump 'operator-selected').SelectNodes('//node[contains(@text,"Field Medic") and contains(@text,"Selected")]').Count){throw 'Controller failed to select the field medic.'}
        SelectRow 'Character: Bunker Guard'
        # Only the disposable guest profile is touched; never capture the PIN field.
        SelectRow 'Set optional PIN'
        foreach($press in 1..4){PadKey 304}
        PadKey 315
        if(!(Dump 'pad-pin-set').SelectNodes('//node[@text="Remove access PIN"]').Count){throw 'Controller did not set the optional PIN'}
        SelectRow 'Remove access PIN'
        foreach($press in 1..4){PadKey 304}
        PadKey 315
        if(!(Dump 'pad-pin-removed').SelectNodes('//node[@text="Set optional PIN"]').Count){throw 'Controller did not remove the PIN'}
        PadKey 311
        PadKey 311 # Play
        if(!(Dump 'pad-play-again').SelectNodes('//node[@text="Achievements"]').Count){throw 'Section wrap failed.'}
        PadAxis 1 30000 # Split Screen
        PadKey 304
        if(!(Dump 'pad-setup').SelectNodes('//node[starts-with(@text,"Map  ")]').Count){throw 'Controller could not enter split-screen setup.'}
        Snap 'menu-split'
        if(!(Dump 'seat-summary').SelectNodes('//node[@text="PLAYER 2"]').Count){throw 'Split setup is missing seat 2.'}
        PadKey 305
        SelectRow 'Deathmatch'
        SelectRow 'Map  '
        if(!(Dump 'map-picker-open').SelectNodes('//node[@text="Choose Map"]').Count){throw 'A did not open and leave the arena picker visible.'}
        SelectRow 'Painted Steps'
        if(!(Dump 'map-picker-confirm').SelectNodes('//node[starts-with(@text,"Map  ") and contains(@text,"Painted Steps")]').Count){
            throw 'The highlighted arena did not persist after A.'
        }
        SelectRow 'Map  '
        PadKey 305
        if(!(Dump 'map-picker-cancel').SelectNodes('//node[starts-with(@text,"Map  ") and contains(@text,"Painted Steps")]').Count){throw 'B changed the selected map.'}
        SelectRow 'Map  '
        SelectRow 'Bunker'
        SelectRow 'Bot Setup'
        $botRow='//node[@class="android.widget.Button" and starts-with(@text,"Bot Skill")]'
        $originalSkill=(Dump 'pad-bot-before').SelectSingleNode($botRow).GetAttribute('text')
        SelectRow 'Bot Skill'
        if((Dump 'pad-bot-changed').SelectSingleNode($botRow).GetAttribute('text') -eq $originalSkill){throw 'Controller did not change bot skill'}
        for($turn=0;$turn -lt 3;$turn++){PadKey 304}
        if((Dump 'pad-bot-restored').SelectSingleNode($botRow).GetAttribute('text') -ne $originalSkill){throw 'Bot selector did not cycle back'}
        PadKey 305
        SelectRow 'Create a class'
        SelectRow 'Edit Class 5'
        function ChooseQuickHands {
            SelectRow 'Perk 1'
            $choices=Dump 'pad-class-perks'
            if(!$choices.SelectNodes('//node[@text="Quick Hands  ·  Lv 1"]').Count){throw 'Missing unlocked perk in pad picker'}
            # Make the choice by its real selected row, not coordinates.
            for($i=0;$i -lt 5;$i++){
                if($choices.SelectNodes('//node[starts-with(@text,"Quick Hands") and (@selected="true" or @focused="true")]').Count){
                    PadKey 304
                    if(!(Dump 'pad-class-draft').SelectNodes('//node[starts-with(@text,"Perk 1") and contains(@text,"Quick Hands")]').Count){throw 'Perk not applied to draft'}
                    return
                }
                PadAxis 1 32000
                $choices=Dump 'pad-class-perks'
            }
            throw 'Could not focus the first unlocked perk with a controller'
        }
        ChooseQuickHands
        PadKey 305
        SelectRow 'Edit Class 5'
        if(!(Dump 'pad-class-discarded').SelectNodes('//node[starts-with(@text,"Perk 1") and contains(@text,"None")]').Count){throw 'Backing out committed an unsaved class'}
        ChooseQuickHands
        SelectRow 'Save & Equip Class'
        SelectRow 'Active Class 5'
        if(!(Dump 'pad-class-saved').SelectNodes('//node[starts-with(@text,"Perk 1") and contains(@text,"Quick Hands")]').Count){throw 'Saved perk missing when reopening active class'}
        PadKey 305
        SelectRow 'Equip default loadout'
        if((Dump 'pad-class-default').SelectNodes('//node[starts-with(@text,"Active Class")]').Count){throw 'Default loadout did not replace saved class'}
        PadKey 305
        SelectRow 'Choose Primary'
        if(!(Dump 'pad-primary').SelectNodes('//node[@text="Choose Primary"]').Count){throw 'No primary picker.'}
        PadKey 304
        SelectRow 'Choose Sidearm'
        if(!(Dump 'pad-sidearm').SelectNodes('//node[@text="Choose Sidearm"]').Count){throw 'No sidearm picker.'}
        PadKey 304
        SelectRow 'Start split-screen'
        if(!(Dump 'pad-select-p2').SelectNodes('//node[starts-with(@text,"Create new profile")]').Count){throw 'Missing P2 profile picker.'}
        PadKey 304
        # Create a profile with pad input, not adb text or a phone keyboard.
        if(!(Dump 'pad-keypad-ready').SelectNodes('//node[@text="a" and @focused="true"]').Count){throw 'Profile keypad did not focus its first character.'}
        PadKey 304
        PadAxis 0 31000
        if(!(Dump 'pad-keypad-right').SelectNodes('//node[@text="b" and @focused="true"]').Count){throw 'Right did not focus the second letter.'}
        PadKey 304
        if(!(Dump 'pad-name').SelectNodes('//node[@class="android.widget.EditText" and @text="ab"]').Count){throw 'Controller text entry failed.'}
        PadKey 315 # Start submits the form without the software keyboard.
        # Map-ready is logged before the GL loading cover is removed. Wait for
        # visible score/equipment text on BOTH seats before injecting or comparing.
        Add-Type -AssemblyName System.Drawing
        $bothLive=$false
        for($attempt=0;$attempt -lt 24;$attempt++){
            Snap '11-split-ready'
            $probe=[Drawing.Bitmap]::new((Join-Path $stage '11-split-ready.png'))
            try{
                $bothLive=$true
                foreach($side in 0,1){
                    $gold=0
                    for($y=700;$y -lt 714;$y++){for($x=185+640*$side;$x -lt 285+640*$side;$x++){
                        $pixel=$probe.GetPixel($x,$y)
                        if($pixel.R -gt 200 -and $pixel.G -gt 140 -and $pixel.B -lt 145){$gold++}
                    }}
                    if($gold -lt 12){$bothLive=$false}
                }
            }finally{$probe.Dispose()}
            if($bothLive){break}
            Start-Sleep -Milliseconds 300
        }
        if(!$bothLive){throw 'Both split HUDs did not become visible; no inputs compared'}
        SendPad @{id=2;command='inject';events=@(1,314,1,0,0,0)}
        Start-Sleep -Milliseconds 650
        Snap '11-split-bunker-p2-board'
        SendPad @{id=2;command='inject';events=@(1,314,0,0,0,0)}
        SendPad @{id=2;command='inject';events=@(1,311,1,0,0,0,1,311,0,0,0,0)}
        Start-Sleep -Milliseconds 450
        Snap '11b-split-bunker-p2-molotov'
        PadKey 315
        if(!(Dump 'pad-match-pause').SelectNodes('//node[@text="Paused"]').Count){throw 'Assigned pad did not pause split match.'}
        PadKey 304
        if(!(Dump 'pause-direct-controls').SelectNodes('//node[starts-with(@text,"Controls:")]').Count){throw 'A did not open live Controls.'}
        PadKey 305
        if(!(Dump 'pause-direct-back').SelectNodes('//node[@text="Paused"]').Count){throw 'B did not return to pause from Controls.'}
        PadAxis 1 32000
        PadKey 304
        if(!(Dump 'pause-direct-settings').SelectNodes('//node[starts-with(@text,"Aim down sights:")]').Count){throw 'Paused Settings inaccessible by pad.'}
        PadKey 305
        Choose 'Main menu'
        Choose 'Competitive Zombies'
        Choose 'Map'
        Choose 'Start split-screen'
        Start-Sleep -Seconds 4
        Snap '12-split-colditz-competitive'
        SendPad @{id=2;command='inject';events=@(3,17,-1,0,0,0)}
        Start-Sleep -Milliseconds 250
        SendPad @{id=2;command='inject';events=@(3,17,0,0,0,0)}
        Start-Sleep -Milliseconds 250
        Snap '12b-split-colditz-p2-shoulder'
        $routing=Adb @('shell','logcat','-d','-s','DeathHandLite:D')
        $routing | Set-Content -LiteralPath (Join-Path $stage 'seat-routing.log')
        foreach($expected in 'Seat assignment: P1=Lite test controller 1; P2=Lite test controller 2','Split input P2 KEYCODE_BUTTON_SELECT','Split input P2 KEYCODE_DPAD_UP'){
            if(-not($routing -match [regex]::Escape($expected))){throw "Wrong split controller routing: $expected"}
        }
        # Physical RB is rebound to logical Cycle. Compare the amber HUD glyphs,
        # independent of the translucent background or moving 3D view.
        Add-Type -AssemblyName System.Drawing
        $before=[Drawing.Bitmap]::new((Join-Path $stage '11-split-bunker-p2-board.png'))
        $after=[Drawing.Bitmap]::new((Join-Path $stage '11b-split-bunker-p2-molotov.png'))
        try{
            foreach($side in 0,1){
                $changed=0
                for($y=700;$y -lt 714;$y++){for($x=185+640*$side;$x -lt 285+640*$side;$x++){
                    $a=$before.GetPixel($x,$y);$b=$after.GetPixel($x,$y)
                    if(($a.R -gt 200 -and $a.G -gt 140 -and $a.B -lt 145) -ne
                       ($b.R -gt 200 -and $b.G -gt 140 -and $b.B -lt 145)){$changed++}
                }}
                if(($side -eq 0 -and $changed -gt 3) -or ($side -eq 1 -and $changed -lt 12)){throw "Unexpected equipment HUD change on seat $($side+1): $changed glyph pixels"}
            }
        }finally{$before.Dispose();$after.Dispose()}
        function LeaveByPad {
            PadKey 315
            if(!(Dump 'extra-pause').SelectNodes('//node[@text="Paused"]').Count){throw 'Pad Start did not pause the current match.'}
            for($n=0;$n -lt 6;$n++){
                $focus=(Dump 'extra-pause-focus').SelectSingleNode('//node[@focused="true"]')
                if($focus.GetAttribute('class') -eq 'android.widget.Button'){break}
                PadAxis 1 32000
            }
            $focus=(Dump 'extra-pause-buttons').SelectSingleNode('//node[@focused="true"]')
            if($focus.GetAttribute('text') -eq 'RESUME'){PadAxis 0 -32000}
            if(!(Dump 'extra-main-menu-action').SelectNodes('//node[@focused="true" and @text="MAIN MENU"]').Count){throw 'Main menu unreachable by controller from pause.'}
            PadKey 304
            if(!(Dump 'extra-returned').SelectNodes('//node[@text="Achievements"]').Count){throw 'Pad-only return to Play failed.'}
        }
        function LiveFrame($name){
            for($try=0;$try -lt 12;$try++){
                Snap $name
                $b=[Drawing.Bitmap]::new((Join-Path $stage "$name.png"))
                try{
                    $ready=$true
                    foreach($side in 0,1){
                        $colors=[Collections.Generic.HashSet[int]]::new()
                        for($y=100;$y -lt 620;$y+=17){for($x=75;$x -lt 570;$x+=19){
                            [void]$colors.Add($b.GetPixel($x+640*$side,$y).ToArgb())
                        }}
                        if($colors.Count -lt 60){$ready=$false}
                    }
                    if($ready){return}
                }finally{$b.Dispose()}
                Start-Sleep -Milliseconds 300
            }
            throw "No rendered two-seat frame for $name"
        }
        foreach($scenario in @(
            @{name='Deathmatch';map='colditz';mode=2;change=$false},
            @{name='Horde Survival';map='colditz';mode=0;change=$false},
            @{name='Horde Survival';map='bunker';mode=0;change=$true},
            @{name='Competitive Zombies';map='bunker';mode=1;change=$false})){
            LeaveByPad
            SelectRow $scenario.name
            if($scenario.change){SelectRow 'Map  '}
            SelectRow 'Start split-screen'
            $mark="Map ready: $($scenario.map) mode=$($scenario.mode) seats=2"
            $ready=$false
            for($n=0;$n -lt 25;$n++){
                $recent=Adb @('shell','logcat','-d','-s','DeathHandLite:I')|Select-String 'Map ready:'|Select-Object -Last 1
                if($recent -and $recent.Line.Contains($mark)){$ready=$true;break}
                Start-Sleep -Milliseconds 200
            }
            if(!$ready){throw "Additional split match not loaded: $mark"}
            LiveFrame "extra-$($scenario.map)-$($scenario.mode)-split"
            if($scenario.mode -eq 0){
                foreach($id in 1,2){
                    SendPad @{id=$id;command='inject';events=@(3,17,-1,0,0,0)}
                    Start-Sleep -Milliseconds 220
                    SendPad @{id=$id;command='inject';events=@(3,17,0,0,0,0)}
                    Start-Sleep -Milliseconds 220
                    LiveFrame "peer-$($scenario.map)-shoulder-$id"
                }
                SendPad @{id=1;command='inject';events=@(3,1,-32000,0,0,0)}
                Start-Sleep -Milliseconds 1250
                SendPad @{id=1;command='inject';events=@(3,1,0,0,0,0)}
                LiveFrame "peer-$($scenario.map)-separated"
            }
        }
    }finally{
        $proc.StandardInput.Close()
        if(!$proc.WaitForExit(5000)){$proc.Kill();$proc.WaitForExit()}
        $proc.Dispose()
    }
    Start-Sleep -Seconds 1
    if(!(Dump 'controller-loss').SelectNodes('//node[@text="Controller disconnected"]').Count){throw 'Lost controller did not pause split-screen.'}
    $proc=[Diagnostics.Process]::Start($info)
    try{
        RegisterPair @(2,1)
        PadKey 315
        Start-Sleep -Seconds 1
        if((Dump 'controller-reconnected').SelectNodes('//node[@text="Controller disconnected" or @text="Paused"]').Count){throw 'Two returned controllers did not resume the match.'}
        $restored=Adb @('shell','logcat','-d','-s','DeathHandLite:I')|Select-String 'Seats restored:'|Select-Object -Last 1
        if(!$restored -or !$restored.Line.Contains('P1=Lite test controller 1; P2=Lite test controller 2')){throw 'Returning pads swapped player profiles.'}
        PadKey 315
        if(!(Dump 'reconnected-p1-pause').SelectNodes('//node[@text="Paused"]').Count){throw 'Reconnected P1 did not regain gameplay control.'}
        PadKey 315
        SendPad @{id=2;command='inject';events=@(1,314,1,0,0,0)}
        Start-Sleep -Milliseconds 650
        LiveFrame 'reconnected-p2-leaderboard'
        SendPad @{id=2;command='inject';events=@(1,314,0,0,0,0)}
        LeaveByPad
        # Settings are changed only on the throwaway guest. A single axis
        # event must scroll a compact page without selecting another action.
        Adb @('shell','wm','size','568x360')|Out-Null
        try{
            PadKey 311
            PadKey 310
            function DetailHold($value){
                SendPad @{id=1;command='inject';events=@(3,5,$value,0,0,0)}
                Start-Sleep -Milliseconds 3400
                SendPad @{id=1;command='inject';events=@(3,5,0,0,0,0)}
                Start-Sleep -Milliseconds 300
            }
            DetailHold 32000
            $small=Dump 'compact-play-detail'
            if(!$small.SelectNodes('//node[contains(@text,"Career kills")]').Count){throw 'Held right stick did not reach the compact operator record'}
            Snap 'compact-play-detail'
            DetailHold -32000
            if(!(Dump 'compact-play-return').SelectNodes('//node[@text="Horde Survival" and @class="android.widget.Button"]').Count){throw 'Right stick did not return to the action rail'}
            PadKey 311
            DetailHold 32000
            if(!(Dump 'compact-split').SelectNodes('//node[@text="PLAYER 2"]').Count){throw 'Compact split menu omitted the second seat'}
            Snap 'compact-split'
            PadKey 310
            PadKey 310
            if(!(Dump 'compact-settings').SelectNodes('//node[starts-with(@text,"Controller layout") and @class="android.widget.Button"]').Count){throw 'Compact Settings not reachable by pad'}
            PadKey 308
            if(!(Dump 'compact-controls').SelectNodes('//node[starts-with(@text,"Vertical sensitivity")]').Count){throw 'Compact controller editor unreachable'}
            PadKey 305
        }finally{Adb @('shell','wm','size','1280x720')|Out-Null}
        PadKey 310 # Settings -> Profiles
        SelectRow 'Player 1  '
        # The host's coordinate tap can land on another item as the compact window
        # returns to full size. Select using the real pad and verify focus before A.
        $picker=Dump 'form-picker'
        if(!$picker.SelectNodes('//node[@text="Choose player 1"]').Count){throw 'Profile picker did not open'}
        $rows=$picker.SelectNodes('//node[@class="android.widget.ListView"]//node[@clickable="true" or @text!=""]').Count
        $selected=$false
        for($step=0;$step -le $rows+1;$step++){
            if($picker.SelectNodes('//node[starts-with(@text,"Create new profile") and (@selected="true" or @focused="true")]').Count){$selected=$true;break}
            PadAxis 1 32000
            $picker=Dump 'form-picker'
        }
        if(!$selected){throw 'Pad could not select Create new profile in the account picker'}
        PadKey 304
        $open=Dump 'form-open'
        if(!$open.SelectNodes('//node[@text="Profile name"]').Count -or !$open.SelectNodes('//node[@class="android.widget.Button" and @text="a" and @focused="true"]').Count){throw 'New profile form did not focus its first letter'}
        PadKey 304
        if(!(Dump 'form-before-loss').SelectNodes('//node[@class="android.widget.EditText" and @text="a"]').Count){throw 'Form did not accept input before disconnect'}
        $proc.StandardInput.Close()
        if(!$proc.WaitForExit(5000)){$proc.Kill();$proc.WaitForExit()}
        $proc.Dispose();$proc=$null
        Start-Sleep -Milliseconds 600
        $lost=Dump 'form-without-pad'
        if(!$lost.SelectNodes('//node[@class="android.widget.EditText" and @text="a"]').Count -or $lost.SelectNodes('//node[@class="android.widget.Button" and @text="b"]').Count){throw 'Disconnect lost the field or left the pad keyboard onscreen'}
        $proc=[Diagnostics.Process]::Start($info)
        RegisterPair
        if(!(Dump 'form-pad-return').SelectNodes('//node[@class="android.widget.Button" and @text="a" and @focused="true"]').Count){throw 'Reconnected pad cannot type into open form'}
        PadAxis 0 32000
        PadKey 304
        if(!(Dump 'form-continued').SelectNodes('//node[@class="android.widget.EditText" and @text="ab"]').Count){throw 'Reconnected input did not preserve and extend the field'}
        PadKey 305
    }finally{
        if($proc){$proc.StandardInput.Close()
            if(!$proc.WaitForExit(5000)){$proc.Kill();$proc.WaitForExit()}
            $proc.Dispose()}
    }
}
