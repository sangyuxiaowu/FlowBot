dotnet publish .\src\FlowBot.App\FlowBot.App.csproj -f net10.0-android -c Release `
-p:AndroidKeyStore=true `
-p:AndroidSigningKeyStore=$env:ANDROID_KEYSTORE_FILE `
-p:AndroidSigningKeyAlias=$env:ANDROID_KEYSTORE_ALIAS `
-p:AndroidSigningKeyPass=$env:ANDROID_KEY_PASS `
-p:AndroidSigningStorePass=$env:ANDROID_STORE_PASS `
-p:AndroidPackageFormat=apk