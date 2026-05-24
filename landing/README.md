# WorkWiseAI Landing Page

Прелендинг для конвертации трафика с YouTube в активных пользователей Telegram бота. **Чистый HTML/CSS/JS** — никаких зависимостей, работает везде.

## 📋 Структура проекта

```
landing/
├── index.html          # Все в одном файле (HTML + CSS + JS)
├── .htaccess           # Оптимизация для Fornex (gzip, кэширование)
└── README.md           # Этот файл
```

## ⚡ Характеристики

| Параметр | Значение |
|---|---|
| **Размер** | ~15 KB (один файл) |
| **Загрузка** | < 1.2 сек на 4G |
| **Mobile-friendly** | 100% адаптивен |
| **Темная тема** | Неоновый стиль (синий + зеленый) |
| **Deep linking** | `?start=lp_top10` для отслеживания |
| **Зависимости** | ❌ Нет (чистый HTML/CSS/JS) |

## 🚀 Быстрое развертывание на Fornex

### Шаг 1️⃣ Подключись к FTP

1. Откройся панель управления **Fornex**
2. Найди **FTP/SFTP** credentials (обычно `ftp.yourdomain.com`)
3. Подключись через:
   - **FileZilla** (рекомендуется)
   - **WinSCP**
   - Встроенный FTP в IDE

### Шаг 2️⃣ Загрузи файлы

Закинь в **`public_html/`** (или нужную папку):

```
public_html/
├── index.html
├── .htaccess
```

**Готово!** Сайт будет доступен сразу.

### Шаг 3️⃣ Проверка

Открой в браузере:
```
https://yourdomain.com/
```

Должны появиться:
- ✅ Хедер с логотипом и счетчиком онлайн
- ✅ Hero блок с предложением
- ✅ 10 вакансий в карточках
- ✅ "How it works" блок
- ✅ Большая кнопка "ЗАПУСТИТЬ БЕСПЛАТНЫЙ РАДАР"

---

## 📝 Редактирование вакансий

Все вакансии **встроены в HTML** (в `<script>` блок).

### Как изменить вакансии:

1. Открой `index.html` в текстовом редакторе
2. Найди блок `const VACANCIES_DATA = { ... }`
3. Отредактируй массив `vacancies`:

```javascript
{
    "id": 1,
    "profession": "Электрик",           // Должность
    "salary_min": 65,                   // Зарплата мин
    "salary_max": 75,                   // Зарплата макс
    "city": "Тель-Авив",                // Город
    "emoji": "⚡",                      // Эмодзи
    "updated_minutes": 3                // Минут назад обновлено
}
```

4. Загрузи обновленный файл на FTP
5. Очисти кэш браузера (Ctrl+Shift+Del)

---

## 🔄 Автоматическое обновление вакансий

Если захочешь автоматически обновлять вакансии из API бота:

### Вариант 1: Через JavaScript (простой)

Раскомментируй функцию в конце скрипта и используй **fetch**:

```javascript
async function loadVacanciesFromAPI() {
    const response = await fetch('https://your-api.com/vacancies?limit=10');
    const data = await response.json();
    // Рендеринг вакансий...
}
```

### Вариант 2: Через сервер (надежный)

Создай простой PHP скрипт на Fornex (опционально):

```php
<?php
header('Content-Type: application/json');
// Парсим вакансии из API бота
$vacancies = fetch_from_bot_api();
echo json_encode($vacancies);
?>
```

А в HTML используй fetch для загрузки.

---

## 🎨 Кастомизация стилей

Все стили находятся в `<style>` блоке (строки 14-500).

### Основные цвета:

```css
/* Неоновый зеленый (основной) */
#00ff88

/* Неоновый голубой */
#00ffff

/* Темный фон */
#0a0e27, #1a1a3e
```

### Изменить цвета:

1. Найди `:root` или замени hex коды
2. Используй инструменты вроде [colordot.co](https://color.hailpixel.com/)
3. Тестируй контрастность на [contrast-ratio.com](https://contrast-ratio.com/)

---

## 📊 Отслеживание трафика

### Google Analytics (опционально)

Добавь перед `</head>`:

```html
<!-- Google Analytics -->
<script async src="https://www.googletagmanager.com/gtag/js?id=G-XXXXX"></script>
<script>
  window.dataLayer = window.dataLayer || [];
  function gtag(){dataLayer.push(arguments);}
  gtag('js', new Date());
  gtag('config', 'G-XXXXX');  <!-- Замени на свой ID -->
</script>
```

### Яндекс.Метрика

```html
<!-- Yandex.Metrica -->
<script type="text/javascript">
    (function(m,e,t,r,i,c,a){m[i]=m[i]||function(){(m[i].a=m[i].a||[]).push(arguments)};
    m[i].l=1*new Date();a=e.createElement(t),r=e.getElementsByTagName(t)[0];
    a.async=1;a.src=c;r.parentNode.insertBefore(a,r)})
    (window, document, "script", "", "ym", "https://mc.yandex.ru/metrica/tag.js", "ym-XXXXX");
</script>
```

Замени `XXXXX` на свой ID.

---

## 🔗 Deep Linking (отслеживание источника)

Кнопка ведет на:
```
https://t.me/WorkWiseAIBot?start=lp_top10
```

Параметр `lp_top10` говорит боту, что юзер пришел с лендинга. В боте сможешь отследить через логирование:

```python
@bot.message_handler(commands=['start'])
def handle_start(message):
    args = message.text.split()
    if len(args) > 1:
        source = args[1]  # 'lp_top10'
        # Логируем источник трафика
        log_user_source(source)
```

---

## 🛠️ Проблемы и решения

### ❌ Проблема: Стили не загружаются

**Решение:** Стили встроены в файл. Если не видно цветов:
- Очисти кэш браузера: `Ctrl+Shift+Del`
- Открой в режиме инкогнито
- Проверь консоль: `F12` → вкладка Console

### ❌ Проблема: Вакансии не показываются

**Решение:** Проверь JSON синтаксис:
- Откройся [jsonlint.com](https://jsonlint.com/)
- Вставь содержимое `VACANCIES_DATA`
- Проверь ошибки

### ❌ Проблема: Кнопка не работает

**Решение:**
- Убедись, что ссылка правильная: `https://t.me/WorkWiseAIBot`
- Проверь, что бот с таким именем существует
- Открой в отдельной вкладке

### ❌ Проблема: Медленная загрузка на Fornex

**Решение:**
- Убедись, что `.htaccess` загружен
- Включи GZIP в панели Fornex
- Очисти кэш CDN (если используется)

---

## 📱 Тестирование на мобильных

Открой на разных устройствах:

```
https://yourdomain.com/
```

Проверь:
- ✅ Текст читаемый на мобильном
- ✅ Кнопка удобная для клика (48px+)
- ✅ Нет горизонтального скролла
- ✅ Вакансии карточки стоят в один столбец

Или используй DevTools браузера:
```
F12 → Toggle device toolbar (Ctrl+Shift+M)
```

---

## 🚀 Дальнейшие улучшения

- [ ] Интегрировать реальные вакансии из API бота
- [ ] Добавить Google Analytics/Яндекс.Метрику
- [ ] A/B тестирование текстов CTA
- [ ] Настроить push-уведомления при закрытии вкладки (опционально)
- [ ] Добавить форму email newsletter
- [ ] Интегрировать PixelFB / VK Pixel для ретаргетинга

---

## 📞 Поддержка Fornex

Если проблемы с хостингом:

1. Откройся **Ticket System** Fornex
2. Убедись, что включены:
   - ✅ mod_rewrite
   - ✅ mod_expires
   - ✅ mod_deflate
   - ✅ HTTPS/SSL (Let's Encrypt)

---

## 📄 Лицензия

© 2026 WorkWiseAI. Все права защищены.

---

**Версия:** 1.0  
**Дата:** 2026-05-18  
**Статус:** Production Ready ✅
