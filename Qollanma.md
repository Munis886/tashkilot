# Tashkilotlar Plus

Sayt https://tashkilot.vercel.app/

Foydalanuvchiga sayt havolasini va Yuklab-olish-kaliti.txt ichidagi kalitni alohida, shaxsiy kanal orqali bering. Birinchi yuklashdan so‘ng Windows dasturini foydalanuvchi yozish huquqiga ega papkada saqlang. Yangilash uchun boshqa ochiq nusxalarni yoping.

## Umumiy ro‘yxat

1.5.2 versiyasida tahrirlash huquqi internet orqali bir marta tekshirilgan foydalanuvchi internetsiz ham tahrir saqlashi mumkin. Tahrirlash oynasida bunday yozuvlar [Navbat] bilan belgilanadi. Navbat Windows profilida shifrlangan holda saqlanadi. Dastur ishga tushganda va har daqiqada internetni tekshiradi. Aloqa tiklangach tahrirlar avtomatik yuboriladi. Oddiy foydalanuvchi tahriri tasdiqlangach umumiy ro‘yxatga kiradi. Serverdagi yozuv o‘zgargan bo‘lsa, navbatdagi tahrirni tekshirib qayta saqlang. O‘chirish uchun internet kerak. Barcha nusxalarni yangilang. Sayt administratori #admin sahifasida “Kirish” orqali foydalanuvchining rolini tanlaydi va adminlikni yoqadi yoki o‘chiradi. Huquqlar Windows profiliga bog‘langan.

Oddiy foydalanuvchi “Saqlash” orqali so‘rov yuboradi. Tasdiqqacha ro‘yxat o‘zgarmaydi. Doimiy ruxsat bilan tashkilot qo‘shish va tahrirlash darhol amalga oshadi. Faqat ko‘rish va nusxalash rolida tahrir yopiq. Adminlik yoqilganda dasturda so‘rovlarni tasdiqlash yoki rad etish, bevosita qo‘shish, tahrirlash va o‘chirish mumkin. Adminlik o‘chirilganda tanlangan rol amal qiladi.

Tahrirlash oynasida “Yangi tashkilot” orqali yozuv qo‘shiladi. Dastur ochilganda va har daqiqada asosiy ro‘yxatdagi o‘zgarishlarni tekshiradi. Internet mavjud bo‘lsa, barcha rollar yangi ma’lumotlarni avtomatik oladi. Tahrirlash oynasi ochiq bo‘lsa, dastur ma’lumotlarni u yopilgandan keyingi tekshiruvda qo‘llaydi.

Serverdagi yozuv bilan mahalliy tahrir to‘qnashsa, asosiy ro‘yxatda server nusxasi ko‘rinadi. Yuborilmagan tahrirni “Tahrirlash” oynasidagi “[Navbat]” yozuvidan ochish mumkin.

Admin o‘chirgan tashkilot yangilanish orqali boshqa nusxalardan ham olib tashlanadi. “Tarix”da faqat oxirgi bosilgan yoki tahrirlab saqlangan tashkilot ko‘rinadi. Qidirish va ro‘yxatni aylantirish tanlovni o‘zgartirmaydi. Tarix va rang rejimi har bir qurilmada alohida saqlanadi.

## Yangi versiyani chiqarish

App.cs o‘zgartirilgach, shu papkada PowerShell orqali quyidagi buyruqni bajaring. Har safar oldingisidan kattaroq versiya raqamini tanlang.

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -Version 1.2.1 -Publish

Buyruq dasturni yig‘adi, sinaydi, shifrlaydi, imzolaydi va GitHub main orqali Vercel saytiga yuboradi. Faqat mahalliy sinov uchun -Publish qismini olib tashlang. Dasturda “Yangilash” tugmasi bosilganda yangi versiya taklif etiladi.

private/sign.xml imzolash kaliti va Yuklab-olish-kaliti.txt faylini xavfsiz joyda zaxiralang. Ularni o‘zgartirish eski nusxalarning yangilanishiga xalaqit beradi. private papkasini, Asos.xlsx, mahalla.xml, dastur EXE faylini va butun loyiha papkasini ochiq saytga yuklamang. Asos.xlsx fayli o‘zgarsa mahalliy tahrirlar boshqa faylga bog‘lanadi. Asosiy bazani almashtirishdan oldin tahrirlarni ko‘chirish zarur.



## 1.2.0 va keyingi versiyalar

1.2.0 yangi imzo va yuklash kalitlarini ishlatadi. Eski nusxalar uchun saytdan bir marta qayta yuklash kerak. Yangi kalitni alohida shaxsiy kanal orqali bering.

Yozuvlar navbatga tushadi. GitHub Actions har besh daqiqaga rejalashtirilgan, ammo kechikishi mumkin. U shifrlangan paketni tashkilot-sync tarmog‘iga joylaydi. Vercel ushbu paketni GitHub’dan qayta olib tekshirgach tahrirlarni tarqatadi. Ilova yangiliklarni har daqiqada tekshiradi.

Nashr uchun faqat Publish.ps1 dagi fayllardan foydalaning. Mahalliy papkani to‘liq GitHub’ga yubormang. Maxfiy fayllarni .gitignore bilan himoyalash oldin yuklangan fayllarni tarixdan olib tashlamaydi.

## VS Code terminalidan nashr qilish

Faqat sayt matni yoki ko‘rinishini yangilash uchun quyidagi buyruqni bajaring. Bu buyruq dastur versiyasini o‘zgartirmaydi.

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Publish.ps1 -SiteOnly

Loyiha papkasida VS Code terminalini ochib quyidagi buyruqni bajaring.

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Deploy.ps1

Yoki Terminal menyusidan Run Task orqali “Tashkilotlar: GitHub orqali nashr qilish” vazifasini tanlang. Dastur saytdagi versiyaning oxirgi raqamini birga oshiradi. Istalgan versiyani belgilash uchun buyruq oxiriga -Version 1.3.0 kabi parametr kiriting.

Nashr sinovlardan keyin tasdiqlangan fayllarni GitHub main tarmog‘iga yuboradi. Vercel avtomatik ravishda shu commitdan saytni yig‘adi. Terminal commit, versiya va paket xeshini tekshirib natijani ko‘rsatadi. Tekshiruv vaqti tugasa, qayta nashr qilishdan oldin Vercel deploy holatini tekshiring. Odatdagi tashkilot tahrirlari uchun Deploy.ps1 ishga tushirilmaydi. Ular GitHub Actions navbati orqali almashiladi.

## Ro‘yxatdan o‘tish va administrator

Sayt administratori “Ro‘yxatdan o‘tish tokeni” bo‘limida 1 yoki 3 soatni tanlab, “Token yaratish”ni bosadi. “Nusxalash” orqali tokenni oling va 5 tagacha foydalanuvchiga shaxsiy kanal orqali yuboring. O‘chirilgan profil ham shu beshta o‘ringa hisoblanadi. Yuklab olish kaliti alohida qoladi. Foydalanuvchi birinchi ochishda internetga ulanib, 2–50 belgili ism va tokenni kiritadi. Besh o‘rin band bo‘lganda yoki token muddati tugaganda keyingi foydalanuvchi uchun yangi token yarating. Muvaffaqiyatli ro‘yxatdan o‘tgach, shu Windows profilida dastur internetsiz ham ochiladi.

Administrator https://tashkilot.vercel.app/#admin manzilida alohida kalit bilan ro‘yxatni ochadi. “Yangilash” yangi ro‘yxatni oladi. “Chiqish” yoki bo‘limni yopish ro‘yxatni yashiradi. Besh daqiqadan so‘ng kalitni qayta kiritish kerak. Administrator kalitini faqat shaxsiy himoyalangan joyda saqlang va GitHub’ga yubormang.

## Mahalliy tarmoq serveri

1.7.9 dan boshlab umumiy ro‘yxatni Vercel API’siz bir LAN ichida ishlatish mumkin. Server bo‘ladigan administrator kompyuterida dasturni ochib, **Sozlamalar → Mahalliy tarmoq serveri va web-admin** bo‘limidan mavjud administrator kalitini kiriting va serverni yoqing. Server ilova ochiq turganda ishlaydi; kompyuter yoki dastur o‘chiq bo‘lsa, boshqa foydalanuvchilar o‘zgarish yubora yoki ololmaydi.

Serverga qo‘shilish:

1. Server oynasidan LAN IP manzilni oling va uni foydalanuvchilarga yuboring. Tarmoq IP manzili o‘zgarmasligi uchun routerda DHCP reservation yoki statik IP belgilang.
2. Server oynasidagi **Sertifikat** tugmasi bilan `.cer` sertifikatini eksport qiling. Uni foydalanuvchilarga ishonchli, shaxsiy kanal orqali bering; sertifikat barmoq izini ham alohida solishtiring.
3. Har bir mijoz kompyuterida dasturni ochib, shu bo‘limdan **Sertifikatni o‘rnatish…** ni tanlang, barmoq izini tekshiring, so‘ng server manzilini `https://<server-IP>:8765` ko‘rinishida kiriting va saqlang. Dasturni qayta oching.
4. Administrator server web-panelida LAN manzilini ochib `#admin` orqali kirsin va ro‘yxatdan o‘tish tokeni yaratsin. Foydalanuvchilar ism va token bilan bir marta ro‘yxatdan o‘tgach, keyingi ishga tushirishda token talab qilinmaydi.

Web-admin va boshqaruv API faqat administrator kaliti yoki admin profili bilan ochiladi. Panelda foydalanuvchilarni boshqarish, rollarni o‘zgartirish, token yaratish va so‘rovlarni tasdiqlash/rad etish mumkin. Oddiy foydalanuvchi o‘zgarishlari tasdiqlangach, LAN’dagi dasturlarga bir daqiqa ichida yetadi. Administrator kompyuterida oldindan sinxronlangan umumiy yozuvlar server birinchi marta yoqilganda ko‘chiriladi. Boshqa kompyuterlardagi yuborilmagan oflayn tahrirlarni serverga ulangach tekshirib qayta yuboring.

Server sertifikati host kompyuterda joriy Windows foydalanuvchisining **Trusted Root Certification Authorities** omboriga avtomatik o‘rnatiladi. Har bir mijoz kompyuterida **Sertifikatni o‘rnatish…** tugmasini bosing, administratordan ishonchli kanal orqali olgan sertifikatni o‘rnating va fingerprintni alohida solishtiring. Server yoqilganda Windows Firewall so‘rasa, faqat xususiy tarmoq uchun ruxsat bering. Serverning `lan.dat` ombori host Windows profiliga bog‘langan himoya bilan shifrlanib `LocalAppData\Tashkilotlar` ichida saqlanadi. Host kompyuterga kirish huquqiga ega shaxslar server ma’lumotlariga ham kira olishi mumkin; Windows hisobini himoyalang va zaxira nusxasini faqat dastur yopiq paytda oling.

Bu rejim Vercel’dagi ommaviy yuklab olish sahifasini almashtirmaydi; faqat umumiy tashkilot ma’lumotlari va admin web-panelini LAN server orqali beradi. LAN serverga o‘tganda, avval Vercel’da ishlatilgan profilni yangi serverda bir marta qayta ro‘yxatdan o‘tkazish talab qilinadi. Vercel API’ga qaytish uchun **Vercel rejimiga qaytish** tugmasini bosing va dasturni qayta oching.

## Bildirishnomalar

1.4.0 dan boshlab sarlavha yonidagi qo‘ng‘iroqcha o‘qilmagan xabarlar sonini ko‘rsatadi. 1.5.1 dan boshlab faqat administrator bildirishnomalarida tahrir vaqti, foydalanuvchi kiritgan nom, tashkilot va o‘zgargan qiymatlar ko‘rinadi. Foydalanuvchi nomi parolsiz ro‘yxatdan o‘tishda kiritilgan ism bo‘lib, tasdiqlangan shaxsni bildirmaydi. Oldingi dasturda tahrirlangan yozuvlarda muallif ko‘rsatilmasligi mumkin. Almashuvda har bir tashkilotning oxirgi 20 tagacha tahriri paket hajmiga qarab uzatiladi. Qabul qilingan xabarlar Windows profilida saqlanadi. Bildirishnomalar ochilganda ro‘yxat o‘qilgan deb belgilanadi.

Nashr paytida foydalanuvchilarga ko‘rinadigan izohni -Notes parametri orqali kiriting. Parametr berilmasa va shu versiya uchun Yangiliklar.txt da matn bo‘lmasa, terminal uni so‘raydi. Izohga maxfiy ma’lumot kiritmang.

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Deploy.ps1 -Notes "Qidiruv tezlashtirildi. / Hisobot oynasi yangilandi."
