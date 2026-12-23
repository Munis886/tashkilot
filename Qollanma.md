# Tashkilotlar Plus

Yuklab olish sahifasi: https://tashkilot.vercel.app/

## Foydalanish

### O‘rnatish va ro‘yxatdan o‘tish

1. Administrator yuborgan sahifani va yuklab olish kalitini alohida, shaxsiy kanal orqali oling.
2. Sahifadan desktop ilovasini yuklab olib, yozish huquqingiz bor papkada ishga tushiring.
3. Birinchi marta ochilganda administrator bergan `https://<server-IP>:8765` manzilini sozlang. Server sertifikatini administrator ishonchli kanal orqali yuborgan bo‘lsa, uni o‘rnating va barmoq izini alohida tekshiring.
4. Ismingiz va administrator bergan ro‘yxatdan o‘tish tokenini kiriting. Profil va token shu Windows hisobiga saqlanadi; keyingi ochishda qayta so‘ralmaydi.
5. Yangi versiya kerak bo‘lsa, administrator bergan sahifadan dasturni qayta yuklab oling. O‘rnatilgan desktop ilova avtomatik yangilanmaydi.

Ilova faqat sozlangan mahalliy LAN serverga ulanadi. Tashkilot ma’lumotlari va foydalanuvchi ma’lumotlari Vercel API’lariga yuborilmaydi. Vercel sahifasi faqat ilovalarni tarqatish va bir martalik migratsiya eksporti uchun ishlatiladi.

### Oddiy foydalanuvchi

1. Tashkilotni STIR, nom, ism, telefon yoki lavozim bo‘yicha qidiring. Qiymatni bosish uni nusxalaydi.
2. Tahrirlash huquqingiz bo‘lsa, tashkilotni tanlab **Tahrirlash**ni bosing yoki **+ Yangi tashkilot** orqali yangi yozuv kiriting.
3. **Oddiy foydalanuvchi** rolida saqlash administratorga tasdiqlash so‘rovini yuboradi. **Doimiy ruxsat** rolida o‘zgarishlar darhol saqlanadi. **Faqat ko‘rish** rolida tahrirlash mumkin emas.
4. Tarmoq uzilganda tahrirlar `[Navbat]` holatida Windows profilingizda shifrlanib qoladi. LAN aloqasi tiklangach dastur ularni avtomatik yuboradi.
5. **Tarix** yaqinda ko‘rilgan yoki tahrirlangan tashkilotni topishga yordam beradi. Yangi umumiy o‘zgarishlar odatda bir daqiqa ichida keladi.

### Administrator

Serverni boshqarish va web-admin faqat alohida `Tashkilotlar-Server.exe` ilovasida mavjud. Administrator kalitini hech kimga bermang va GitHub’ga joylamang.

1. Server ilovasini oching, administrator kalitini kiriting va **Serverni yoqish**ni bosing.
2. **Web-admin** orqali LAN panelini oching: `https://<server-IP>:8765/#admin`. Shu yerda 1 yoki 3 soat amal qiladigan token yarating va foydalanuvchiga shaxsiy kanal orqali yuboring. Bitta token bilan ko‘pi bilan 5 profil ro‘yxatdan o‘tadi.
3. Panelda foydalanuvchilarni bloklash, rol va administrator huquqini o‘zgartirish, tokenlarni boshqarish mumkin.
4. Desktop ilovadagi **So‘rovlar** orqali oddiy foydalanuvchilar yuborgan o‘zgarishlarni tasdiqlang yoki rad eting. Tashkilotni bevosita tahrirlash yoki o‘chirish uchun desktop ilovadan foydalaning.

### Muammo yuz bersa

- **Token qabul qilinmadi:** token to‘liq kiritilganini tekshiring. Muddati tugagan yoki besh profil ishlatgan bo‘lsa, yangi token oling.
- **LAN serverga ulanmadi:** server ilovasi ishlayotganini, xususiy LAN IP va `:8765` portini, mijozda sertifikat o‘rnatilganini hamda Windows Firewall’da Private network ruxsatini tekshiring.
- **O‘zgarish `[Navbat]`da qoldi:** server kompyuteriga ulanish va server holatini tekshiring; desktop dasturni ochiq qoldiring.
- **Ruxsat yo‘q yoki profil topilmadi:** administrator panelida profilingiz bloklanmaganini va kerakli rol berilganini tekshirtiring.

## Vercel ma’lumotlarini LAN’ga bir martalik ko‘chirish

1. `https://tashkilot.vercel.app/#admin` sahifasini ochib administrator kaliti bilan kiring.
2. **Vercel ma’lumotlarini yuklab olish** tugmasi orqali migratsiya JSON faylini saqlang. Faylda profillar, taklif tokenlari, tokenni tekshirish kaliti, tashkilotlar va kutilayotgan so‘rovlar bo‘lishi mumkin.
3. Bu fayl shifrlanmagan maxfiy zaxira nusxasidir. Uni chat, email yoki GitHub orqali yubormang; faqat server kompyuteriga ishonchli usulda ko‘chiring.
4. Server kompyuterida `Tashkilotlar-Server.exe`ni oching va **Vercel ma’lumotlarini import qilish**ni tanlang. Importni serverni yoqishdan oldin bajaring.
5. Importdan keyin administrator kaliti bilan serverni yoqing va mijozlarda LAN manzilini sozlang. Migratsiya eski profil identifikatorlarini saqlaydi.
6. Tekshiruvdan so‘ng Vercel API migratsiya eksportidan boshqa ma’lumot amallari uchun yopiladi. Eski desktop nusxalarini LAN’ga ulang va yangilang; Vercel API’ga qaytish funksiyasi yo‘q.

## Alohida LAN serverini sozlash

1. Yuklab olish sahifasidagi **Alohida server ilovasi**ni yuklab olib, server kompyuterida oching.
2. Migratsiya kerak bo‘lsa, avval yuqoridagi JSON faylini import qiling. Keyin administrator kaliti bilan serverni ishga tushiring.
3. Server ilovasida ko‘rsatilgan xususiy IP manzilni mijozlarga yuboring. Kompyuterda bir nechta IP bo‘lsa, Ethernet/Wi-Fi adapterining jismoniy LAN manzilidan foydalaning; imkon bo‘lsa routerda DHCP reservation belgilang.
4. **Sertifikatni eksport qilish** tugmasi bilan `.cer` faylini oling. Uni mijozlarga ishonchli shaxsiy kanal orqali bering va SHA-256 barmoq izini alohida solishtiring.
5. Mijoz desktop ilovasida **Sozlamalar → Mahalliy serverga ulanish…** ni ochib sertifikatni o‘rnating, so‘ng `https://<server-IP>:8765` manzilini saqlang.
6. Administrator **Web-admin** orqali panelga kiradi. Oddiy foydalanuvchilar LAN panelini boshqara olmaydi; har qanday administrator kalitini maxfiy saqlang.

Server `LocalAppData\Tashkilotlar\lan.dat` faylida Windows foydalanuvchisiga bog‘langan himoya bilan saqlanadi. Server ilovasi yopilganda LAN xizmati to‘xtaydi. Zaxira nusxasini faqat server to‘xtatilgan paytda oling. Windows hisobini va server kompyuterini himoyalang.

## Nashr qilish

Yangi versiya uchun `Build.ps1` desktop va alohida server ilovalarini yig‘adi, sinaydi, shifrlangan yuklab olish paketini tayyorlaydi va `Publish.ps1` orqali GitHub/Vercel’ga yuboradi. Nashrdan keyin Vercel’da faqat yuklab olish fayllari va migratsiya eksporti qoladi; dastur ichidan Vercel API’ga ma’lumot yuborilmaydi.

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -Version 1.8.1 -Notes "LAN server ajratildi" -Publish

Mahalliy sinov uchun `-Publish` parametrini olib tashlang. Server kompyuteri va mijozlardagi ilovalarni yangi versiyaga qo‘lda almashtiring. Ishlayotgan serverni yangilashdan oldin to‘xtating. `private\` papkasini, imzolash/yuklab olish kalitlarini, shaxsiy ma’lumotlar bazasini yoki migratsiya faylini GitHub’ga joylamang.
