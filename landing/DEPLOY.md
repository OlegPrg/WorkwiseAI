# 🚀 Развертывание на Fornex (Пошагово)

## 1️⃣ Подготовка FTP

### Вариант A: FileZilla (рекомендуется)

1. Скачай **FileZilla Client** (бесплатная): https://filezilla-project.org/
2. Открой → File → Site Manager
3. Создай новый сайт:
   - **Host:** `ftp.yourdomain.com` (или `sftp://...` если SFTP)
   - **Port:** `21` (или `22` для SFTP)
   - **Username:** Из письма Fornex (обычно `your-username`)
   - **Password:** Из письма Fornex
   - **Encryption:** "Use explicit FTP over TLS if available"
4. Нажми **Connect**

### Вариант B: WinSCP (альтернатива)

1. Скачай WinSCP: https://winscp.net/
2. Новое подключение:
   - **Host:** `ftp.yourdomain.com`
   - **Username:** из письма Fornex
   - **Password:** из письма Fornex
3. Жми **Login**

### Вариант C: Прямо из IDE (VS Code)

1. Установи расширение **FTP-Sync** или **Remote Explorer**
2. Создай файл `.ftpconfig` в папке проекта:

```json
{
    "host": "ftp.yourdomain.com",
    "username": "your-username",
    "password": "your-password",
    "port": 21,
    "secure": false,
    "protocol": "ftp",
    "uploadOnSave": false,
    "passive": true,
    "debug": false,
    "privateKeyPath": null,
    "passphrase": null,
    "remotePath": "/public_html/",
    "ignore": [
        "\\.git",
        "\\.DS_Store"
    ]
}
```

3. Правый клик на папку → Upload to FTP

---

## 2️⃣ Загрузка файлов

### Способ 1: Через FileZilla

1. **Слева** (локальный компьютер): навигируй к папке `landing/`
2. **Справа** (FTP сервер): перейди в `/public_html/`
3. Выбери файлы в левой панели:
   - `index.html`
   - `.htaccess`
4. Перетащи в правую панель (или правый клик → Upload)
5. Жди загрузки ✅

### Способ 2: Через панель Fornex (если есть)

1. Открой панель управления Fornex
2. Найди **Файловый менеджер** (File Manager)
3. Загрузи файлы кнопкой "Upload"

### Способ 3: Через встроенный upload сервера

```bash
# Если у тебя SSH доступ:
scp index.html user@yourdomain.com:/public_html/
scp .htaccess user@yourdomain.com:/public_html/
```

---

## 3️⃣ Проверка загрузки

### В FileZilla:

- ✅ Файлы должны быть видны в папке `/public_html/`
- ✅ Размер `index.html` должен быть ~15 KB

### На сервере (опционально):

Подключись через SSH и проверь:

```bash
ls -la /home/user/public_html/
cat /home/user/public_html/index.html
```

---

## 4️⃣ Первый запуск

### Открой в браузере:

```
https://yourdomain.com/
```

(или на подпапку, если загружал в другое место)

### Что должно быть видно:

1. ✅ Темный фон с неоновыми цветами
2. ✅ Логотип "W⚡" сверху слева
3. ✅ "42 онлайн" справа
4. ✅ Большой заголовок "Хватит кормить кабланов!"
5. ✅ 10 карточек вакансий
6. ✅ Большая зеленая кнопка "ЗАПУСТИТЬ БЕСПЛАТНЫЙ РАДАР"

### Если ничего не видно:

- 🔄 Очисти кэш: `Ctrl+Shift+Del` → очисти кэш браузера
- 🔄 Открой в режиме инкогнито: `Ctrl+Shift+N`
- 🔄 Проверь консоль: `F12` → Console → видны ли ошибки?

---

## 5️⃣ Оптимизация

### Проверь скорость загрузки:

1. Открой в Google PageSpeed Insights:
   ```
   https://pagespeed.web.dev/
   ```
   Вставь свой домен

2. Результат должен быть > 90/100 для мобильных

### Если медленно:

1. Убедись, что `.htaccess` загружен (включает GZIP)
2. В панели Fornex включи:
   - ✅ GZIP Compression
   - ✅ Browser Caching
   - ✅ HTTPS (Let's Encrypt)

---

## 6️⃣ Редактирование вакансий

### Способ 1: Прямо через FTP

1. Правый клик на `index.html` → Download
2. Отредактируй локально в текстовом редакторе (VS Code, Sublime, etc.)
3. Найди блок `const VACANCIES_DATA = { ... }`
4. Измени вакансии (смотри примеры ниже)
5. Сохрани и загрузи обратно

### Способ 2: Через встроенный редактор Fornex

1. В панели управления → Файловый менеджер
2. Правый клик на `index.html` → Edit
3. Найди `VACANCIES_DATA`
4. Измени данные
5. Сохрани

### Пример редактирования:

```javascript
// НАЙДИ ЭТО:
{
    "id": 1,
    "profession": "Электрик",
    "salary_min": 65,
    "salary_max": 75,
    "city": "Тель-Авив",
    "emoji": "⚡",
    "updated_minutes": 3
}

// ИЗМЕНИ НА:
{
    "id": 1,
    "profession": "Программист",     // ← Новая профессия
    "salary_min": 150,               // ← Новая зарплата
    "salary_max": 200,
    "city": "Иерусалим",             // ← Новый город
    "emoji": "💻",                   // ← Новый эмодзи
    "updated_minutes": 1             // ← Обновлено сейчас
}
```

⚠️ **Важно:** Синтаксис JSON должен быть правильный (проверь кавычки, запятые).

---

## 7️⃣ Проблемы и решения

### ❌ "403 Forbidden" при открытии сайта

**Причина:** Неправильные права доступа к файлам

**Решение:**
1. В FileZilla: Правый клик на файл → File Permissions → Установи `644`
2. На папку → `755`

### ❌ ".htaccess файл игнорируется"

**Причина:** Модуль `mod_rewrite` отключен на сервере

**Решение:**
1. Открой тикет в Fornex Support
2. Проси включить `mod_rewrite` и `mod_deflate`

### ❌ "Белый экран" вместо сайта

**Причина:** Обычно синтаксическая ошибка в HTML

**Решение:**
1. Открой `F12` → Console → видны ошибки?
2. Проверь, что файл полностью загрузился (15+ KB)
3. Убедись, что кодировка UTF-8

### ❌ "Слишком медленно загружается"

**Решение:**
1. Убедись, что GZIP включен (в `.htaccess`)
2. Очисти кэш браузера
3. Открой в другом браузере
4. Проверь скорость интернета

---

## 8️⃣ Следующие шаги

### Добавить аналитику:

Добавь в `<head>` перед `</head>`:

```html
<!-- Google Analytics -->
<script async src="https://www.googletagmanager.com/gtag/js?id=G-XXXXX"></script>
<script>
  window.dataLayer = window.dataLayer || [];
  function gtag(){dataLayer.push(arguments);}
  gtag('js', new Date());
  gtag('config', 'G-XXXXX');
</script>
```

### Добавить домен:

1. В панели Fornex → Домены
2. Убедись, что домен указывает на правильную папку `/public_html/`
3. Включи HTTPS (Let's Encrypt — обычно автоматически)

### Отслеживание трафика:

1. Создай проект в Google Analytics
2. Получи ID (вида `G-XXXXX`)
3. Добавь код выше
4. Проверяй трафик в реальном времени

---

## 🎉 Готово!

Если всё работает — поздравляю! 🚀

Твой лендинг live и готов принимать трафик.

**Что дальше:**
- 📊 Отслеживай метрики в аналитике
- 🔄 Обновляй вакансии каждый день
- 📈 Тестируй и оптимизируй CTA текст
- 🎯 Запусти рекламу с YouTube

---

**Вопросы?** Создай тикет в Fornex Support или проверь раздел "Проблемы и решения" выше.

**Версия:** 1.0  
**Дата:** 2026-05-18  
**Статус:** Production Ready ✅
