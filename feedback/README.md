# 展-RBLX多開器 意見箱

- `index.html` 意見箱(給使用者)  
- `admin.html` 後台(只有你能登入)

## 設定(約 10 分鐘)

1. [Firebase 控制台](https://console.firebase.google.com) 建立專案 → **Build → Firestore Database** 建立資料庫(正式模式)。
2. **Build → Authentication → Sign-in method** 開啟「電子郵件/密碼」,到「使用者」新增你自己的帳號,**複製那一列的使用者 UID**。
3. **專案設定 → 你的應用程式 → 新增網頁應用程式**,把 `firebaseConfig` 貼進 `firebase-config.js`。
4. 打開 `firestore.rules`,把 `PASTE_ADMIN_UID` 換成步驟 2 的 UID,再到 Firestore → 規則貼上並發佈(或 `firebase deploy --only firestore:rules`)。
5. 上線:`firebase init hosting` 之後 `firebase deploy`,或丟到任何靜態空間(GitHub Pages 也行)。
   本機測試請用 `npx serve`,不要直接雙擊開檔案(登入需要網址)。
6. 後台網址是 `你的網址/admin.html`。若要用網域登入,記得到 Authentication → 設定 → 授權網域加入你的網域。

## 從多開器開啟意見箱(自動帶入版本)

```csharp
var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
Process.Start(new ProcessStartInfo($"https://你的網址/?v={v}") { UseShellExecute = true });
```

## 防洗版

表單有隱藏欄位陷阱、60 秒冷卻,Firestore 規則限制欄位格式與長度,且使用者只能新增、不能讀取。
若仍被洗版,可在 Firebase 開啟 App Check(reCAPTCHA)。
