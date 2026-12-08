/* ============================================================================
   position_history.sql — история проверок позиций (для графиков)
   ----------------------------------------------------------------------------
   База: z217499 (см. App_Code/PositionHistory.vb, константа DatabaseName).

   Зачем отдельная таблица и отдельная база. История — это данные для графиков, а не
   для работы сайта: в основной базе она раздувала бы бэкапы и мешала бы основной
   таблице. Подключение берётся из строки сайта и отличается только именем базы.

   Таблица создаётся и сама при первой записи из /stat?view=position (CREATE TABLE
   под IF OBJECT_ID). Этот файл нужен, если у логина сайта нет права на создание
   таблиц: выполните его один раз под учётной записью, у которой права есть.

   Поля:
     Id            — суррогатный ключ;
     BatchId       — одно нажатие кнопки «Проверить список»: по нему видно, какие
                     строки проверялись вместе;
     CheckedAtUtc  — когда проверяли, UTC (МСК = UTC+3);
     QueryText     — запрос;
     TargetUrl     — проверяемый сайт/страница, как его ввели;
     RegionId      — регион Яндекса (213 — Москва);
     MaxPages      — сколько страниц просили;
     Position      — позиция; 0 — сайт не найден среди проверенных страниц;
                     NULL — проверка не удалась (см. ErrorText), точки в графике нет;
     FoundUrl      — какой адрес совпал (для страницы внутри сайта);
     PagesChecked  — сколько страниц успели посмотреть;
     DocsChecked   — сколько документов просмотрено;
     ElapsedMs     — сколько заняла проверка, мс;
     ErrorText     — текст ошибки, NULL у успешных проверок.
   ============================================================================ */

IF OBJECT_ID(N'dbo.YandexPositionHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.YandexPositionHistory
    (
        Id           BIGINT IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_YandexPositionHistory PRIMARY KEY,
        BatchId      UNIQUEIDENTIFIER NOT NULL,
        CheckedAtUtc DATETIME2(0) NOT NULL
            CONSTRAINT DF_YandexPositionHistory_CheckedAtUtc DEFAULT (SYSUTCDATETIME()),
        QueryText    NVARCHAR(400) NOT NULL,
        TargetUrl    NVARCHAR(500) NOT NULL,
        RegionId     INT NOT NULL,
        MaxPages     INT NOT NULL,
        Position     INT NULL,
        FoundUrl     NVARCHAR(2000) NULL,
        PagesChecked INT NOT NULL,
        DocsChecked  INT NOT NULL,
        ElapsedMs    INT NULL,
        ErrorText    NVARCHAR(1000) NULL
    );

    CREATE INDEX IX_YandexPositionHistory_Query_Date
        ON dbo.YandexPositionHistory (QueryText, CheckedAtUtc DESC);

    CREATE INDEX IX_YandexPositionHistory_Batch
        ON dbo.YandexPositionHistory (BatchId);
END;
GO

/* ----------------------------------------------------------------------------
   Примеры выборок для будущего графика.

   Последняя проверка по каждому запросу:

       SELECT QueryText, CheckedAtUtc, Position, FoundUrl, PagesChecked
       FROM dbo.YandexPositionHistory
       WHERE TargetUrl = N'hotel24.ru' AND RegionId = 213 AND ErrorText IS NULL
         AND CheckedAtUtc = (SELECT MAX(h2.CheckedAtUtc)
                             FROM dbo.YandexPositionHistory h2
                             WHERE h2.QueryText = dbo.YandexPositionHistory.QueryText
                               AND h2.TargetUrl = dbo.YandexPositionHistory.TargetUrl
                               AND h2.RegionId = dbo.YandexPositionHistory.RegionId);

   Точки для графика по одному запросу (день — минимум за день):

       SELECT CAST(DATEADD(hour, 3, CheckedAtUtc) AS DATE) AS DayMsk,
              MIN(Position) AS BestPosition
       FROM dbo.YandexPositionHistory
       WHERE QueryText = N'гостиница Москва'
         AND TargetUrl = N'hotel24.ru'
         AND RegionId = 213
         AND ErrorText IS NULL
       GROUP BY CAST(DATEADD(hour, 3, CheckedAtUtc) AS DATE)
       ORDER BY DayMsk;
   ---------------------------------------------------------------------------- */
