param([string]$BuildStage,[string]$Sdk,[string]$Jdk,[string]$Keystore)
$ErrorActionPreference='Stop'
$stage=(New-Item -ItemType Directory -Path (Join-Path $BuildStage 'qa-instrumentation')).FullName
$tools=Join-Path $Sdk 'build-tools/36.0.0'
$api=Join-Path $Sdk 'platforms/android-36/android.jar'
$env:JAVA_HOME=$Jdk
function Run($bin,[string[]]$argv){& $bin @argv;if($LASTEXITCODE){throw "$bin failed"}}
$classes=New-Item -ItemType Directory -Path "$stage/classes"
$appJar=Join-Path $BuildStage 'classes.jar'
Run "$Jdk/bin/javac.exe" @('-source','17','-target','17','-classpath',"$api;$appJar",'-d',$classes.FullName,"$PSScriptRoot/CareerCheck.java","$PSScriptRoot/EffectsCheck.java","$PSScriptRoot/LookParityTest.java","$PSScriptRoot/WallBuyActivityCheck.java","$PSScriptRoot/MatchStartupCheck.java")
Run "$Jdk/bin/jar.exe" @('--create','--file',"$stage/qa.jar",'-C',$classes.FullName,'.')
$dex=New-Item -ItemType Directory -Path "$stage/dex"
Run "$tools/d8.bat" @('--lib',$api,'--classpath',$appJar,'--min-api','26','--output',$dex.FullName,"$stage/qa.jar")
Run "$tools/aapt2.exe" @('link','--manifest',"$PSScriptRoot/AndroidManifest.xml",'-I',$api,'-o',"$stage/base.apk")
Run "$Jdk/bin/jar.exe" @('--update','--file',"$stage/base.apk",'-C',$dex.FullName,'classes.dex')
Run "$tools/zipalign.exe" @('-f','4',"$stage/base.apk","$stage/aligned.apk")
Run "$tools/apksigner.bat" @('sign','--ks',$Keystore,'--ks-key-alias','lite-dev','--ks-pass','env:DHLITE_KEYSTORE_PASSWORD','--out',"$stage/check.apk","$stage/aligned.apk")
