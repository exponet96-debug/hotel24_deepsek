-- Заголовок страницы лендинга города/улицы (Landing.aspx) — "Гостиницы на Тверской улице,
-- Москва" и т.п. Раньше строился в VB (Landing.aspx.vb, GetPageTitle) — та же логика,
-- перенесённая сюда. VB-код (App_Code/HotelsCommon.vb, HotelsDb.GetLandingPageTitle) вызывает
-- эту процедуру с уже резолвленными названиями (без обращения к другим таблицам за именами
-- внутри самой процедуры) и на любой ошибке вызова (в т.ч. если процедура ещё не создана)
-- откатывается на тот же расчёт в VB — так что после деплоя этого скрипта поведение сайта
-- не меняется, просто текст теперь собирается здесь.
--
-- Развернуть в базе z217499 (та же, где street/parts — см. StreetDatabaseName в
-- App_Code/HotelsCommon.vb и комментарий в web.config).

CREATE OR ALTER PROCEDURE [dbo].[usp_GetLandingPageTitle]
    @StreetNamePred NVARCHAR(255) = NULL,  -- улица в предложном падеже ("на Тверской улице")
    @CityNamePred   NVARCHAR(255) = NULL,  -- город в предложном падеже ("в Москве")
    @StreetName     NVARCHAR(255) = NULL,  -- улица в исходном виде ("Тверская улица")
    @CityName       NVARCHAR(255) = NULL,  -- город в исходном виде ("Москва")
    @PartAreaName   NVARCHAR(255) = NULL   -- район/округ, если есть (", Центральный округ")
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @AreaSuffix NVARCHAR(300) = N'';
    IF @PartAreaName IS NOT NULL AND LTRIM(RTRIM(@PartAreaName)) <> N''
        SET @AreaSuffix = N', ' + @PartAreaName;

    DECLARE @Title NVARCHAR(500);

    IF @StreetNamePred IS NOT NULL AND LTRIM(RTRIM(@StreetNamePred)) <> N''
    BEGIN
        SET @Title = N'Гостиницы ' + @StreetNamePred;
        IF @CityNamePred IS NOT NULL AND LTRIM(RTRIM(@CityNamePred)) <> N''
            SET @Title = @Title + N' ' + @CityNamePred;
        SET @Title = @Title + @AreaSuffix;
    END
    ELSE IF @StreetName IS NOT NULL AND LTRIM(RTRIM(@StreetName)) <> N''
    BEGIN
        SET @Title = N'Гостиницы рядом с ' + @StreetName + @AreaSuffix;
    END
    ELSE IF @CityNamePred IS NOT NULL AND LTRIM(RTRIM(@CityNamePred)) <> N''
    BEGIN
        -- Лендинг на весь город (street не задан) — тот же порядок проверок, что в VB-фолбэке.
        SET @Title = N'Гостиницы ' + @CityNamePred + @AreaSuffix;
    END
    ELSE IF @CityName IS NOT NULL AND LTRIM(RTRIM(@CityName)) <> N''
    BEGIN
        SET @Title = N'Гостиницы в городе ' + @CityName + @AreaSuffix;
    END
    ELSE
    BEGIN
        SET @Title = N'Гостиницы рядом с локацией';
    END

    SELECT @Title AS Title;
END
GO
