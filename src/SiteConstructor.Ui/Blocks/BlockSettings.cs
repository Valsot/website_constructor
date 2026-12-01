namespace SiteConstructor.Web.Blocks;

// Настройки блоков. Каждое свойство с [Field] — поле формы в админке; JSON хранится в Block.Data.
// Значения по умолчанию — то, что получает новый блок, добавленный в редакторе.

// ───────────────────────────── Обложка ─────────────────────────────

public enum HeroVariant
{
    [Option("Иллюстрация с карточками-цифрами")] Showcase,
    [Option("Пункты и цифры под иллюстрацией")] Facts,
}

public sealed class HeroBlock
{
    [Field("Вариант вёрстки")] public HeroVariant Variant { get; set; } = HeroVariant.Showcase;
    [Field("Метка над заголовком", Hint = "Небольшая плашка: «Аудиторская компания · Москва · Вся Россия».")]
    public string Badge { get; set; } = "";
    [Field("Заголовок", Kind = FieldKind.Heading, Hint = "Часть в *звёздочках* выделяется цветом и курсивом.")]
    public string Title { get; set; } = "Заголовок *с акцентом*";
    [Field("Текст", Kind = FieldKind.Multiline)] public string Text { get; set; } = "";
    [Field("Пункты с галочками", Kind = FieldKind.Lines, OnlyFor = "Facts")]
    public List<string> Bullets { get; set; } = [];

    [Field("Текст", Group = "Главная кнопка")] public string PrimaryText { get; set; } = "Оставить заявку";
    [Field("Ссылка", Kind = FieldKind.Link, Group = "Главная кнопка")] public string PrimaryLink { get; set; } = "#contact";
    [Field("Текст", Group = "Вторая кнопка", Hint = "Пусто — кнопки нет. Для варианта «Пункты и цифры» вторая кнопка — телефон из настроек, если здесь пусто.")]
    public string SecondaryText { get; set; } = "";
    [Field("Ссылка", Kind = FieldKind.Link, Group = "Вторая кнопка")] public string SecondaryLink { get; set; } = "";

    [Field("Иллюстрация", Kind = FieldKind.Image, Group = "Картинка")] public string Image { get; set; } = "";
    [Field("Описание картинки (alt)", Group = "Картинка")] public string ImageAlt { get; set; } = "";

    [Field("Фото", Kind = FieldKind.Image, Group = "Карточка эксперта", OnlyFor = "Showcase")] public string ExpertPhoto { get; set; } = "";
    [Field("Заголовок", Group = "Карточка эксперта", OnlyFor = "Showcase", Hint = "Пусто — карточки нет.")] public string ExpertTitle { get; set; } = "";
    [Field("Текст", Group = "Карточка эксперта", OnlyFor = "Showcase")] public string ExpertText { get; set; } = "";
    [Field("Текст ссылки", Group = "Карточка эксперта", OnlyFor = "Showcase")] public string ExpertLinkText { get; set; } = "Подробнее";
    [Field("Ссылка", Kind = FieldKind.Link, Group = "Карточка эксперта", OnlyFor = "Showcase")] public string ExpertLink { get; set; } = "#team";

    [Field("Подпись", Group = "Карточка с графиком", OnlyFor = "Showcase")] public string ChartLabel { get; set; } = "";
    [Field("Год", Group = "Карточка с графиком", OnlyFor = "Showcase")] public string ChartYear { get; set; } = "";
    [Field("Число", Group = "Карточка с графиком", OnlyFor = "Showcase")] public string ChartValue { get; set; } = "";
    [Field("Рост", Group = "Карточка с графиком", OnlyFor = "Showcase", Hint = "Например, +24%.")] public string ChartDelta { get; set; } = "";
    [Field("Пояснение", Group = "Карточка с графиком", OnlyFor = "Showcase")] public string ChartCaption { get; set; } = "";

    [Field("Число", Group = "Маленькая карточка", OnlyFor = "Showcase")] public string BadgeValue { get; set; } = "";
    [Field("Подпись", Group = "Маленькая карточка", OnlyFor = "Showcase")] public string BadgeCaption { get; set; } = "";

    [Field("Подпись", Group = "Тёмная карточка", OnlyFor = "Showcase")] public string DarkLabel { get; set; } = "";
    [Field("Число", Group = "Тёмная карточка", OnlyFor = "Showcase")] public string DarkValue { get; set; } = "";
    [Field("Пояснение", Group = "Тёмная карточка", OnlyFor = "Showcase")] public string DarkCaption { get; set; } = "";
    [Field("Надпись у кружков", Group = "Тёмная карточка", OnlyFor = "Showcase", Hint = "Например, +497. Пусто — без кружков.")] public string DarkMore { get; set; } = "";

    [Field("Цифры под иллюстрацией", ItemLabel = "Цифра", OnlyFor = "Facts")]
    public List<StatItem> Facts { get; set; } = [];

    [Field("Показать мессенджеры и телефон под обложкой", OnlyFor = "Showcase")] public bool ShowContacts { get; set; } = true;
}

// ───────────────────────────── Услуги ─────────────────────────────

public sealed class ServiceItem
{
    [Field("Значок", Kind = FieldKind.Icon)] public string Icon { get; set; } = "file-check";
    [Field("Название")] public string Title { get; set; } = "Новая услуга";
    [Field("Описание", Kind = FieldKind.Multiline)] public string Text { get; set; } = "";
    [Field("Срок", Hint = "«от 2 недель», «индивидуально».")] public string Term { get; set; } = "";
    [Field("Цена", Hint = "«от 175 000 ₽». Пусто — цена не показывается.")] public string Price { get; set; } = "";
    [Field("Текст ссылки")] public string LinkText { get; set; } = "Подробнее об услуге";
    [Field("Ссылка", Kind = FieldKind.Link)] public string Link { get; set; } = "";
    [Field("Выделить рамкой")] public bool Highlight { get; set; }
    [Field("Надпись на рамке", Hint = "«Рекомендуем».")] public string HighlightText { get; set; } = "Рекомендуем";
}

public sealed class ServicesBlock
{
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "Услуги и стоимость";
    [Field("Подзаголовок", Kind = FieldKind.Multiline)] public string Subtitle { get; set; } = "";
    [Field("Услуги", ItemLabel = "Услуга")] public List<ServiceItem> Items { get; set; } = [new()];
    [Field("Сколько показывать сразу", Hint = "Остальные — под кнопкой «Показать ещё». 0 — все.")] public int VisibleCount { get; set; } = 6;
    [Field("Примечание под карточками", Kind = FieldKind.Multiline)] public string Note { get; set; } = "";
}

// ───────────────────────────── Команда ─────────────────────────────

public sealed class IconText
{
    [Field("Значок", Kind = FieldKind.Icon)] public string Icon { get; set; } = "award";
    [Field("Текст")] public string Text { get; set; } = "";
}

public sealed class PersonItem
{
    [Field("Фото", Kind = FieldKind.Image)] public string Photo { get; set; } = "";
    [Field("Имя")] public string Name { get; set; } = "Имя Фамилия";
    [Field("Должность")] public string Role { get; set; } = "";
    [Field("Факты", ItemLabel = "Факт")] public List<IconText> Facts { get; set; } = [];
}

public sealed class TeamBlock
{
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "Наша команда";
    [Field("Подзаголовок")] public string Subtitle { get; set; } = "";
    [Field("Люди", ItemLabel = "Человек")] public List<PersonItem> People { get; set; } = [new()];
    [Field("Цитата", Kind = FieldKind.Multiline)] public string Quote { get; set; } = "";
    [Field("Автор цитаты")] public string QuoteAuthor { get; set; } = "";
    [Field("Заголовок меток")] public string TagsTitle { get; set; } = "";
    [Field("Метки", Kind = FieldKind.Lines)] public List<string> Tags { get; set; } = [];
    [Field("Текст кнопки")] public string ButtonText { get; set; } = "";
    [Field("Ссылка кнопки", Kind = FieldKind.Link)] public string ButtonLink { get; set; } = "#contact";
}

// ───────────────────────────── Клиенты (бегущая строка) ─────────────────────────────

public sealed class ClientsBlock
{
    [Field("Подпись")] public string Title { get; set; } = "Среди наших клиентов";
    [Field("Названия", Kind = FieldKind.Lines)] public List<string> Items { get; set; } = [];
}

// ───────────────────────────── Этапы ─────────────────────────────

public sealed class StepItem
{
    [Field("Заголовок")] public string Title { get; set; } = "Этап";
    [Field("Текст", Kind = FieldKind.Multiline)] public string Text { get; set; } = "";
    [Field("Выделить цветом")] public bool Highlight { get; set; }
}

public sealed class StepsBlock
{
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "Как мы работаем";
    [Field("Подзаголовок", Kind = FieldKind.Multiline)] public string Subtitle { get; set; } = "";
    [Field("Этапы", ItemLabel = "Этап")] public List<StepItem> Steps { get; set; } = [new()];
    [Field("Текст кнопки")] public string ButtonText { get; set; } = "";
    [Field("Ссылка кнопки", Kind = FieldKind.Link)] public string ButtonLink { get; set; } = "#contact";
}

// ───────────────────────────── Преимущества ─────────────────────────────

public enum FeaturesVariant
{
    [Option("Карточки в 3 колонки, яркие значки")] Cards,
    [Option("Компактные карточки, светлые значки")] Compact,
    [Option("Две колонки, значок слева")] Wide,
}

public sealed class FeatureItem
{
    [Field("Значок", Kind = FieldKind.Icon)] public string Icon { get; set; } = "check";
    [Field("Заголовок")] public string Title { get; set; } = "Преимущество";
    [Field("Текст", Kind = FieldKind.Multiline)] public string Text { get; set; } = "";
}

public sealed class FeaturesBlock
{
    [Field("Вариант вёрстки")] public FeaturesVariant Variant { get; set; } = FeaturesVariant.Cards;
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "Почему мы";
    [Field("Подзаголовок", Kind = FieldKind.Multiline)] public string Subtitle { get; set; } = "";
    [Field("Пункты", ItemLabel = "Пункт")] public List<FeatureItem> Items { get; set; } = [new()];
    [Field("Текст кнопки")] public string ButtonText { get; set; } = "";
    [Field("Ссылка кнопки", Kind = FieldKind.Link)] public string ButtonLink { get; set; } = "#contact";
}

// ───────────────────────────── Призыв ─────────────────────────────

public sealed class CalloutBlock
{
    [Field("Текст", Kind = FieldKind.Multiline)] public string Text { get; set; } = "Не уверены? Опишите задачу — ответим на консультации.";
    [Field("Текст кнопки")] public string ButtonText { get; set; } = "Оставить заявку";
    [Field("Ссылка кнопки", Kind = FieldKind.Link)] public string ButtonLink { get; set; } = "#contact";
}

// ───────────────────────────── Цифры ─────────────────────────────

public sealed class StatItem
{
    [Field("Подпись сверху")] public string Label { get; set; } = "";
    [Field("Число или слово")] public string Value { get; set; } = "100+";
    [Field("Пояснение")] public string Caption { get; set; } = "";
}

public sealed class StatsBlock
{
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "Мы в цифрах";
    [Field("Подзаголовок")] public string Subtitle { get; set; } = "";
    [Field("Карточки", ItemLabel = "Карточка")] public List<StatItem> Items { get; set; } = [new()];
}

// ───────────────────────────── Отзывы ─────────────────────────────

public sealed class ReviewItem
{
    [Field("Текст отзыва", Kind = FieldKind.Multiline)] public string Text { get; set; } = "";
    [Field("Автор")] public string Author { get; set; } = "";
    [Field("Должность, компания")] public string Position { get; set; } = "";
    [Field("Ссылка на полный отзыв", Kind = FieldKind.Link, Hint = "Например, скан письма (PDF). Пусто — без ссылки.")] public string Link { get; set; } = "";
}

public sealed class ReviewsBlock
{
    [Field("Подпись")] public string Title { get; set; } = "Отзывы клиентов";
    [Field("Отзывы", ItemLabel = "Отзыв")] public List<ReviewItem> Items { get; set; } = [new()];
    [Field("Текст ссылки")] public string LinkText { get; set; } = "Читать полный отзыв";
    [Field("Подсказка под лентой")] public string Footnote { get; set; } = "Листайте — отзывы идут по кругу";
}

// ───────────────────────────── Заявка и контакты ─────────────────────────────

public sealed class ContactBlock
{
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "Оставьте заявку";
    [Field("Подзаголовок", Kind = FieldKind.Multiline)] public string Subtitle { get; set; } = "";
    [Field("Шаг 1")] public string StepOne { get; set; } = "Заявка";
    [Field("Шаг 2")] public string StepTwo { get; set; } = "Перезвоним в рабочее время";
    [Field("Пункты с галочками", Kind = FieldKind.Lines)] public List<string> Bullets { get; set; } = [];
    [Field("Текст кнопки")] public string ButtonText { get; set; } = "Оставить заявку";
    [Field("Подпись под кнопкой")] public string ButtonNote { get; set; } = "";
    [Field("Сообщение после отправки")] public string SuccessText { get; set; } = "Спасибо! Заявка принята — скоро перезвоним.";
    [Field("Показать карточку контактов")] public bool ShowContacts { get; set; } = true;
    [Field("Примечание в карточке контактов", Kind = FieldKind.Multiline)] public string ContactsNote { get; set; } = "";
}

// ───────────────────────────── Вопросы ─────────────────────────────

public sealed class FaqItem
{
    [Field("Вопрос")] public string Question { get; set; } = "Вопрос?";
    [Field("Ответ", Kind = FieldKind.Markup)] public string Answer { get; set; } = "";
}

public sealed class FaqBlock
{
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "Частые вопросы";
    [Field("Подзаголовок")] public string Subtitle { get; set; } = "";
    [Field("Вопросы", ItemLabel = "Вопрос")] public List<FaqItem> Items { get; set; } = [new()];
    [Field("Текст под вопросами")] public string Note { get; set; } = "";
    [Field("Текст кнопки")] public string ButtonText { get; set; } = "";
    [Field("Ссылка кнопки", Kind = FieldKind.Link)] public string ButtonLink { get; set; } = "#contact";
}

// ───────────────────────────── Статьи ─────────────────────────────

public sealed class ArticlesBlock
{
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "Статьи";
    [Field("Подзаголовок", Kind = FieldKind.Multiline)] public string Subtitle { get; set; } = "";
    [Field("Сколько статей", Hint = "Последние по дате. 0 — все.")] public int Count { get; set; } = 3;
    [Field("Текст ссылки на все статьи", Hint = "Пусто — без ссылки.")] public string AllText { get; set; } = "Все статьи";
    [Field("Ссылка на все статьи", Kind = FieldKind.Link)] public string AllLink { get; set; } = "/articles";
    [Field("Узкая колонка", Hint = "Для отдельной страницы со списком статей.")] public bool Narrow { get; set; }
}

// ───────────────────────────── Текст ─────────────────────────────

public sealed class TextBlock
{
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "";
    [Field("Текст", Kind = FieldKind.Markup)] public string Body { get; set; } = "Текст блока.";
}

// ───────────────────────────── Заголовок страницы ─────────────────────────────

public sealed class PageTitleBlock
{
    [Field("Текст ссылки «назад»", Hint = "Пусто — без ссылки.")] public string BackText { get; set; } = "";
    [Field("Ссылка «назад»", Kind = FieldKind.Link)] public string BackLink { get; set; } = "/";
    [Field("Заголовок", Kind = FieldKind.Heading)] public string Title { get; set; } = "Заголовок страницы";
    [Field("Подзаголовок", Kind = FieldKind.Multiline)] public string Subtitle { get; set; } = "";
    [Field("Узкая колонка")] public bool Narrow { get; set; } = true;
}
