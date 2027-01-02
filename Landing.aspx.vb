Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Web
Imports System.Web.UI
Imports System.Web.Script.Serialization
Imports System.Web.UI.WebControls
Imports System.Text.RegularExpressions
Imports HotelsApp

''' <summary>
''' Быстрый лендинг под конкретную улицу: HotelsNearby.aspx?street_id=123 → Landing.aspx?street_id=123.
''' Показывает отели из bigdata.dbo.Hotels (не hotels_select и не API Яндекса) — эта база уже
''' содержит "прошедшие" через Яндекс данные (фото, рейтинг, удобства и т.д.) статически в БД,
''' поэтому страница открывается быстро, без живых запросов к API. Полноценный поиск (в т.ч. живой,
''' через Яндекс) вынесен на отдельную страницу Search_yandex.aspx — переход туда через встроенный SearchForm.
''' </summary>
Public Class Landing
    Inherits System.Web.UI.Page

    ''' <summary>Сколько гостиниц на одной странице и в порции «Показать ещё».</summary>
    ' 30.12.2026: было 10, владелец попросил пагинацию по 30 гостиниц на страницу.
    Private Const PageSize As Integer = 30

    ''' <summary>
    ''' Потолок радиуса выдачи лендинга, км. Выше него не поднимается ни радиус по
    ''' умолчанию, ни ?radius= из адреса: 20 км — это ещё "рядом", а на сотне
    ''' километров страница города начинала выдавать гостиницы соседних городов.
    '''
    ''' Пошаговый поиск в процедуре (usp_LandingHotelSearch) сам упирается в меньшее
    ''' из переданного радиуса и своего потолка, поэтому лестница шагов обрезается по
    ''' этому же значению: 0.5, 1, 3, 6, 12, 20 км.
    ''' </summary>
    Private Const MaxRadiusKm As Double = 200

    ' street_id сюда не входит — он часть канонического пути (CanonicalPath), а не query string.
    '
    ' checkin/checkout/adults — выбранные даты и гости. Это такая же часть состояния страницы,
    ' как фильтры: без них пагинация и сортировка сбрасывали бы выбор человека на
    ' сегодня-завтра.
    Private Shared ReadOnly StateKeys As String() = {
        "radius", "pricemin", "pricemax", "sort", "page", "metro", "district", "beach", "cur",
        "checkin", "checkout", "adults", "action"
    }

    Protected HasSearched As Boolean = False
    Protected ErrorMessage As String = ""
    Protected ResolvedStreetName As String = ""
    Protected ResolvedCityName As String = ""
    ' Предложный падеж (street.street_pred / city.city_pred) — для GetPageTitle().
    Protected ResolvedStreetNamePred As String = ""
    Protected ResolvedCityNamePred As String = ""
    ' Родительный падеж города (city.city_rod) — для описания страницы вида
    ' "Гостиницы и отели Москвы". В справочнике пусто — приедет именительный.
    Protected ResolvedCityNameGenitive As String = ""
    ' city_id областного центра региона, в котором стоит город (parts.obl_center). 0 — у
    ' региона центр не указан; это "неизвестно", а не "город не центр", см. CityRegionSuffix.
    Protected ResolvedPartOblCenterCityId As Integer = 0
    ' Предложный падеж типа населённого пункта (city_type.city_type_pred, например "в
    ' деревне"/"на острове") — для fallback-заголовка лендинга города без city_pred, см.
    ' BuildPageTitleFallback. "в городе" по умолчанию (см. HotelsDb.GeoPoint.CityTypePrepositional).
    Protected ResolvedCityTypePred As String = "в городе"
    ' URL-слаги (street.street_url / city.city2) и city_id — для хлебных крошек (RenderBreadcrumbs).
    Protected ResolvedStreetUrl As String = ""
    Protected ResolvedCityUrl As String = ""
    Protected ResolvedCityId As Integer = 0
    Protected ResolvedStreetId As Integer = 0
    ' Лендинг по конкретному объекту таблицы vok — ЖД вокзалу или аэропорту (см.
    ' HotelsDb.GetVokzalCoordinatesWithCity) — тот же приём, что у ResolvedStreetId/street_id,
    ' только URL /{city2}/{city_id}/vokzal/{vok2}/{vok_id} (вокзал, vok_type=1) или
    ' /{city2}/{city_id}/aeroport/{vok2}/{vok_id} (аэропорт, vok_type=2) — см.
    ' VokUrlSegment/VokCatalogLabel. VokPageTitle/VokPageH1 — готовые SEO-тексты из самой
    ' таблицы (колонки title/h1), не вычисляются в VB, см. GetPageTitle/GetPageH1.
    Protected ResolvedVokId As Integer = 0
    Protected ResolvedVokName As String = ""
    Protected ResolvedVokNamePred As String = ""
    Protected ResolvedVokUrlSlug As String = ""
    Protected ResolvedVokType As Integer = 0
    Protected VokPageTitle As String = ""
    ' Готовые SEO-тексты города из справочника (city.title/city.description) — тот же
    ' приём, что VokPageTitle выше у вокзалов. "" — колонка пуста (или её
    ' нет), тогда заголовок и описание страницы считаются как раньше, см. GetPageTitle
    ' и GetPageDescription.
    Protected CityPageDescription As String = ""
    Protected VokPageH1 As String = ""
    ' vok.snipet. На странице больше не показывается: строку под заголовком собирает
    ' BuildVokSnippetLine по единому шаблону, чтобы она была одинаковой у всех вокзалов и
    ' аэропортов. Поле оставлено — значение из БД под рукой, если текст решат вернуть.
    Protected VokSnipetLine As String = ""
    Protected ResolvedVokMetroNearJson As String = ""
    Protected ResolvedVokStreetNearJson As String = ""
    Protected ResolvedVokMallsNearJson As String = ""
    Protected ResolvedVokVokNearJson As String = ""
    ' Лендинг по конкретной станции метро (таблица metro, см.
    ' HotelsDb.GetMetroStationCoordinatesWithCity) — тот же приём, что у ResolvedStreetId/
    ' ResolvedVokId, URL /{city2}/{city_id}/metro/{slug}/{metro_id}. В отличие от street/vok у
    ' metro нет своей колонки-слага в БД — ResolvedMetroUrlSlug считается на лету через
    ' HotelsFormat.Slugify (см. CanonicalPath), а не читается из GeoPoint. metro_id — отдельный
    ' query-параметр от уже существующего "metro" (id станции для фильтра "Метро" поверх
    ' city/street/vok-лендинга, см. SelectedMetroStation) — это разные механизмы: тут целая
    ' отдельная страница станции, там просто переопределение точки поиска на текущей странице.
    Protected ResolvedMetroId As Integer = 0
    Protected ResolvedMetroName As String = ""
    Protected ResolvedMetroSlug As String = ""
    ' Лендинг научного центра (таблица science, см.
    ' HotelsDb.GetScienceCoordinatesWithCity) — тот же приём, что у ResolvedMetroId, только
    ' URL /{city2}/{city_id}/science/hotels-near-science/{science_id}. Слаг в адресе у всех
    ' записей этого типа один и тот же ("hotels-near-science", см. ScienceHref в
    ' Science.aspx.vb), поэтому пары Slug тут нет.
    Protected ResolvedScienceId As Integer = 0
    Protected ResolvedScienceName As String = ""
    ' Название в творительном падеже (science.name_tvor) — для "Гостиницы рядом с
    ' Институтом океанологии". "" — колонки нет или значение пустое.
    Protected ResolvedScienceNameInstr As String = ""
    ' Категория объекта из science.json_ ("Научно-исследовательский институт") — подставляется
    ' в сниппет, чтобы по названию было понятно, что это за место. "" — категории нет.
    Protected ResolvedScienceCategory As String = ""
    Protected ResolvedScienceMetroNearJson As String = ""
    Protected ResolvedScienceVokNearJson As String = ""
    Protected ResolvedScienceStreetNearJson As String = ""

    ' Слаг научного центра в адресе. У таблицы science своей колонки-слага нет, и csstest_2
    ' ждёт для всех записей этого типа одну и ту же строку (@frend_url = 'hotels-near-science'),
    ' поэтому она зашита здесь так же, как в ScienceHref в Science.aspx.vb.
    Private Const ScienceUrlSlug As String = "hotels-near-science"

    ' Лендинг музея (таблица museums, см. HotelsDb.GetMuseumCoordinatesWithCity) — устроен
    ' один в один с научным центром, URL /{city2}/{city_id}/museums/hotels-near-museum/{id}.
    Protected ResolvedMuseumId As Integer = 0
    Protected ResolvedMuseumName As String = ""
    ' То же, что ResolvedScienceNameInstr, но у музея: колонка name_tvor есть не у всех
    ' справочников, наличие проверяет HotelsDb.HasTableColumn.
    Protected ResolvedMuseumNameInstr As String = ""
    ' То же, что ResolvedScienceCategory, но у музея ("Музей", "Картинная галерея").
    Protected ResolvedMuseumCategory As String = ""

    ' Слаг музея в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех записей одну
    ' и ту же строку — ровно как в MuseumHref в Museums.aspx.vb.
    Private Const MuseumUrlSlug As String = "hotels-near-museum"

    ' Лендинг городской клинической больницы (таблица clinical_hospitals, см.
    ' HotelsDb.GetClinicalHospitalCoordinatesWithCity) — устроен один в один с музеем, URL
    ' /{city2}/{city_id}/city-clinical-hospitals/hotels-city-clinical-hospital/{id}.
    Protected ResolvedHospitalId As Integer = 0
    Protected ResolvedHospitalName As String = ""
    ' Название в творительном падеже и категория — как у музея, "" если колонки нет или
    ' значение пустое.
    Protected ResolvedHospitalNameInstr As String = ""
    Protected ResolvedHospitalCategory As String = ""

    ' Слаг больницы в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех записей одну
    ' и ту же строку — ровно как в ClinicalHospitalHref в ClinicalHospitals.aspx.vb.
    Private Const HospitalUrlSlug As String = "hotels-city-clinical-hospital"

    ' Лендинг торгового центра (таблица torg_center, см. HotelsDb.GetMallCoordinatesWithCity) —
    ' устроен один в один с музеем, URL /{city2}/{city_id}/malls/hotels-near-mall/{id}.
    Protected ResolvedMallId As Integer = 0
    Protected ResolvedMallName As String = ""
    ' Название в творительном падеже и категория — как у музея, "" если колонки нет или
    ' значение пустое.
    Protected ResolvedMallNameInstr As String = ""
    Protected ResolvedMallCategory As String = ""

    ' Слаг торгового центра в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех
    ' записей одну и ту же строку — ровно как в MallHref в Malls.aspx.vb.
    Private Const MallUrlSlug As String = "hotels-near-mall"

    ' Лендинг концертного зала (таблица concerthalls, см.
    ' HotelsDb.GetConcertHallCoordinatesWithCity) — устроен один в один с музеем, URL
    ' /{city2}/{city_id}/concert-halls/hotels-near-concert-hall/{id}.
    Protected ResolvedHallId As Integer = 0
    Protected ResolvedHallName As String = ""
    ' Название в творительном падеже и категория — как у музея, "" если колонки нет или
    ' значение пустое.
    Protected ResolvedHallNameInstr As String = ""
    Protected ResolvedHallCategory As String = ""

    ' Слаг концертного зала в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех
    ' записей одну и ту же строку — ровно как в ConcertHallHref в ConcertHalls.aspx.vb.
    Private Const HallUrlSlug As String = "hotels-near-concert-hall"

    ' Лендинг госучреждения (таблица government, см.
    ' HotelsDb.GetGovernmentAgencyCoordinatesWithCity) — устроен один в один с музеем, URL
    ' /{city2}/{city_id}/government-agencies/hotels-near-government-agency/{id}.
    Protected ResolvedAgencyId As Integer = 0
    Protected ResolvedAgencyName As String = ""
    ' Название в творительном падеже и категория — как у музея, "" если колонки нет или
    ' значение пустое.
    Protected ResolvedAgencyNameInstr As String = ""
    Protected ResolvedAgencyCategory As String = ""

    ' Слаг госучреждения в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех записей
    ' одну и ту же строку — ровно как в GovernmentAgencyHref в GovernmentAgencies.aspx.vb.
    Private Const AgencyUrlSlug As String = "hotels-near-government-agency"

    ' Лендинг учебного заведения (таблица edu_export, см.
    ' HotelsDb.GetEduCoordinatesWithCity) — устроен один в один с музеем, URL
    ' /{city2}/{city_id}/edu/hotels-near-university/{id}.
    Protected ResolvedEduId As Integer = 0
    Protected ResolvedEduName As String = ""
    ' Название в творительном падеже и категория — как у музея, "" если колонки нет или
    ' значение пустое.
    Protected ResolvedEduNameInstr As String = ""
    Protected ResolvedEduCategory As String = ""

    ' Слаг учебного заведения в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех
    ' записей одну и ту же строку — ровно как в EduHref в Edu.aspx.vb.
    Private Const EduUrlSlug As String = "hotels-near-university"

    ' Лендинг автовокзала (таблица busvokzal, см.
    ' HotelsDb.GetBusStationCoordinatesWithCity) — устроен один в один с музеем, URL
    ' /{city2}/{city_id}/bus-stations/hotels-near-bus-station/{id}. Это не vok_id: у
    ' железнодорожных вокзалов и аэропортов своя таблица и свои готовые h1/title.
    Protected ResolvedStationId As Integer = 0
    Protected ResolvedStationName As String = ""
    ' Название в творительном падеже и категория — как у музея, "" если колонки нет или
    ' значение пустое.
    Protected ResolvedStationNameInstr As String = ""
    Protected ResolvedStationCategory As String = ""

    ' Слаг автовокзала в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех записей
    ' одну и ту же строку — ровно как в BusStationHref в BusStations.aspx.vb.
    Private Const StationUrlSlug As String = "hotels-near-bus-station"

    ' Адрес объекта и его тип в родительном падеже — для строки сниппета «Для посещения
    ' автовокзала… рядом с адресом: …». Поля общие на все лендинги мест (музей, наука,
    ' больница, ТЦ, концертный зал, госучреждение, вуз, автовокзал): одновременно активна
    ' всегда ровно одна ветка резолва, поэтому держать их по одному на тип незачем.
    '
    ' Родительный падеж зашит строкой на каждый тип: в справочниках его нет, а собрать из
    ' названия категории нельзя — «Автовокзал» -> «автовокзала» правилами не выводится.
    ' Лендинг военкомата (таблица voenkomats, см.
    ' HotelsDb.GetVoenkomatCoordinatesWithCity) — устроен один в один с музеем, URL
    ' /{city2}/{city_id}/mil/hotels-near-voenkomat/{id}.
    Protected ResolvedVoenkomatId As Integer = 0
    Protected ResolvedVoenkomatName As String = ""
    ' Название в творительном падеже и категория — как у музея, "" если колонки нет или
    ' значение пустое.
    Protected ResolvedVoenkomatNameInstr As String = ""
    Protected ResolvedVoenkomatCategory As String = ""

    ' Слаг военкомата в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех записей
    ' одну и ту же строку — ровно как в VoenkomatHref в Voenkomats.aspx.vb.
    Private Const VoenkomatUrlSlug As String = "hotels-near-voenkomat"

    ' Лендинг жилого комплекса (таблица residential_complex, см.
    ' HotelsDb.GetResidentialComplexCoordinatesWithCity) — устроен один в один с музеем, URL
    ' /{city2}/{city_id}/residential-complex/hotels-near-residential-complex/{id}.
    Protected ResolvedComplexId As Integer = 0
    Protected ResolvedComplexName As String = ""
    ' Творительного падежа у этой таблицы нет вовсе, поле всегда пустое — заголовок идёт по
    ' запасной ветке. Категория есть, она из json_ ("Жилой комплекс").
    Protected ResolvedComplexNameInstr As String = ""
    Protected ResolvedComplexCategory As String = ""

    ' Слаг ЖК в адресе. В отличие от остальных справочников он не взят из csstest_2 — этого
    ' типа там нет вовсе, маршрут заведён с нуля, см. Rewrites_residential_complex_landing.
    Private Const ComplexUrlSlug As String = "hotels-near-residential-complex"

    ' Лендинг бани (таблица bathhouse, см. HotelsDb.GetBathhouseCoordinatesWithCity) —
    ' устроен один в один с ЖК, URL /{city2}/{city_id}/bathhouses/hotels-near-bathhouse/{id}.
    Protected ResolvedBathhouseId As Integer = 0
    Protected ResolvedBathhouseName As String = ""
    ' Творительного падежа у этой таблицы нет, поле всегда пустое — заголовок идёт по
    ' запасной ветке. Категория есть, она из json_ ("Баня").
    Protected ResolvedBathhouseNameInstr As String = ""
    Protected ResolvedBathhouseCategory As String = ""

    ' Слаг бани в адресе. В csstest_2 гео bathhouses есть, но frend_url для него не задан,
    ' поэтому строка выбрана здесь, см. Rewrites_bathhouses_landing в web.config.
    Private Const BathhouseUrlSlug As String = "hotels-near-bathhouse"

    ' Лендинг суда (таблица law_court, см. HotelsDb.GetLawCourtCoordinatesWithCity), URL
    ' /{city2}/{city_id}/law-court/{law_court2}/{id}.
    '
    ' Константы слага здесь, в отличие от остальных мест, нет: у судов он настоящий, из
    ' колонки law_court2, поэтому хранится в ResolvedCourtUrlSlug и в канонический адрес
    ' подставляется оттуда — как у вокзалов (ResolvedVokUrlSlug) и станций метро.
    ' Лендинг ресторана (таблица restaurant, см. HotelsDb.GetRestaurantCoordinatesWithCity) —
    ' устроен один в один с музеем, URL
    ' /{city2}/{city_id}/restaurants/hotels-near-restaurant/{id}.
    Protected ResolvedRestaurantId As Integer = 0
    Protected ResolvedRestaurantName As String = ""
    Protected ResolvedRestaurantNameInstr As String = ""
    Protected ResolvedRestaurantCategory As String = ""

    ' Слаг ресторана в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех записей
    ' одну и ту же строку — ровно как в RestaurantHref в Restaurants.aspx.vb.
    Private Const RestaurantUrlSlug As String = "hotels-near-restaurant"

    ' Лендинг церкви (таблица churches, см. HotelsDb.GetChurchCoordinatesWithCity) — устроен
    ' один в один с рестораном, URL /{city2}/{city_id}/churches/hotels-near-church/{id}.
    Protected ResolvedChurchId As Integer = 0
    Protected ResolvedChurchName As String = ""
    Protected ResolvedChurchNameInstr As String = ""
    Protected ResolvedChurchCategory As String = ""

    ' Слаг церкви в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех записей одну
    ' и ту же строку — ровно как в ChurchHref в Churches.aspx.vb.
    Private Const ChurchUrlSlug As String = "hotels-near-church"

    ' Лендинг ЗАГСа (таблица zags, см. HotelsDb.GetZagsCoordinatesWithCity) — устроен один в
    ' один с церковью, URL /{city2}/{city_id}/zags/hotels-near-zags/{id}.
    Protected ResolvedZagsId As Integer = 0
    Protected ResolvedZagsName As String = ""
    Protected ResolvedZagsNameInstr As String = ""
    Protected ResolvedZagsCategory As String = ""

    ' Слаг ЗАГСа в адресе. Своей колонки у таблицы нет, csstest_2 ждёт для всех записей одну
    ' и ту же строку — ровно как в ZagsHref в Zags.aspx.vb.
    Private Const ZagsUrlSlug As String = "hotels-near-zags"

    ' Лендинг экспоцентра (таблица expocenter, см. HotelsDb.GetExpoCoordinatesWithCity), URL
    ' /{city2}/{city_id}/expo/{expocenter_translit}/{id}.
    '
    ' Константы слага здесь нет: у экспоцентров он настоящий, из колонки expocenter_translit
    ' (так же собирает ссылку каталог — ExpoCenterHref в ExpoCenters.aspx.vb), поэтому
    ' хранится в ResolvedExpoUrlSlug и в канонический адрес подставляется оттуда — как у
    ' пляжей, судов и районов.
    Protected ResolvedExpoId As Integer = 0
    Protected ResolvedExpoName As String = ""
    Protected ResolvedExpoUrlSlug As String = ""
    Protected ResolvedExpoNameInstr As String = ""
    Protected ResolvedExpoCategory As String = ""

    ''' <summary>
    ''' Текст про экспоцентры в строке под заголовком — то, чего общая формулировка про любой
    ''' объект не говорит: у выставок свой ритм спроса, и человек ищет жильё под даты события,
    ''' а не просто рядом с адресом. Встаёт между адресом объекта и призывом забронировать,
    ''' см. BuildPlaceSnippetLine.
    '''
    ''' Два места в нём меняются от страницы к странице, и оба из настоящих данных, а не из
    ''' перестановки слов:
    '''
    '''   * город в предложном падеже (city_pred, готовый, вместе с предлогом — "в Москве");
    '''     не заполнен — "в городе Москва", как в строках вокзала и метро;
    '''   * цифры текущей выдачи (SearchResultFacts) последним предложением — сколько найдено,
    '''     от какой цены, в каком радиусе. Они меняются и от объекта к объекту, и ото дня ко
    '''     дню, и в заголовке лендинга точки их нет, так что на странице это не повтор.
    '''
    ''' Остальное — общая часть, одна на все экспоцентры: это утверждение про выставки как
    ''' таковые, и переписывать его синонимами ради непохожести значило бы множить
    ''' околотекст, который поисковик всё равно не считает за содержание.
    '''
    ''' Цифры приезжают из SearchResultFacts уже экранированными (там H() стоит на каждом
    ''' куске), а вся строка экранируется ещё раз на месте вывода. Двойное экранирование
    ''' здесь безвредно ровно потому, что в этих кусках только цифры, пробелы и знак валюты —
    ''' ни одного символа, который H() трогает. Появится там что-то кроме них — брать факты
    ''' придётся неэкранированными, как это уже сделано для меток каталогов
    ''' (CatalogSummaryLabels против CatalogSummaryPhrase).
    ''' </summary>
    ''' <summary>
    ''' Текст про ночные клубы в строке под заголовком — то, чего общая формулировка не
    ''' говорит: сюда приходят не "посмотреть объект", а остаться ночевать после клуба.
    ''' Встаёт между адресом объекта и призывом забронировать, см. BuildPlaceSnippetLine.
    '''
    ''' Меняется от страницы к странице три вещи, и все из настоящих данных:
    '''
    '''   * само название клуба в вопросе — в творительном падеже (name_tvor), если колонка
    '''     есть и заполнена, иначе как есть. "рядом с Brilliant Jazz Club" на латинице
    '''     читается одинаково в любом падеже, а русское название без name_tvor останется в
    '''     именительном — это меньшее зло, чем дырка на месте названия;
    '''   * город ("приезжают в город Москва"); не заполнен — оборот выкидывается целиком,
    '''     а не оставляет "приезжают в город для посещения";
    '''   * цифры текущей выдачи последним предложением (SearchResultFacts) — те же, что в
    '''     h1 городского лендинга, меняются и от клуба к клубу, и ото дня ко дню.
    '''
    ''' Про экранирование цифр — см. ExpoSnippetExtraText, там тот же случай и тот же разбор.
    ''' </summary>
    ''' <summary>
    ''' Текст про посольства в строке под заголовком — про то, чего общая формулировка не
    ''' говорит: сюда едут за консульско-визовым обслуживанием, и ночлег нужен на время
    ''' ожидания результата. Встаёт между адресом объекта и призывом забронировать, см.
    ''' BuildPlaceSnippetLine.
    '''
    ''' Меняется то же, что и у ночных клубов (см. NightClubSnippetExtraText): название в
    ''' творительном падеже, город и цифры текущей выдачи. Там же разбор про экранирование.
    '''
    ''' В присланном тексте перед вопросительным знаком стоял пробел ("Франции ?") — здесь
    ''' он убран: на странице это выглядело бы опечаткой, а не особенностью текста.
    ''' </summary>
    Private Function EmbassySnippetExtraText() As String
        Dim embassyName As String = If(Not String.IsNullOrEmpty(ResolvedEmbassyNameInstr),
                                       ResolvedEmbassyNameInstr, ResolvedEmbassyName)

        Dim cityPart As String = ""
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            cityPart = " в город " & ResolvedCityName
        End If

        Dim text As String =
            "Почему все ищут гостиницы рядом с " & embassyName & "? Для иногородних, " &
            "которым требуется консульско-визовое обслуживание, после оформления документов " &
            "зачастую необходимо время для ожидания результатов собеседования или подачи на " &
            "визу. В этом случае на помощь приходят варианты проживания в гостиницах в " &
            "непосредственной близости от посольств и консульств. Зачастую посетители " &
            "визовых центров специально приезжают" & cityPart & " для посещения того или " &
            "иного посольства, в этом случае абсолютно благоразумно заранее забронировать " &
            "отель рядом – в шаговой доступности."

        Dim facts As List(Of String) = SearchResultFacts()
        If facts.Count > 0 Then
            text &= " " & WithCapitalFirst(String.Join(", ", facts)) & "."
        End If

        Return text
    End Function

    Private Function NightClubSnippetExtraText() As String
        Dim clubName As String = If(Not String.IsNullOrEmpty(ResolvedNightClubNameInstr),
                                    ResolvedNightClubNameInstr, ResolvedNightClubName)

        Dim cityPart As String = ""
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            cityPart = " в город " & ResolvedCityName
        End If

        Dim text As String =
            "Почему все ищут гостиницы рядом с " & clubName & "? Совершенно нормальная " &
            "ситуация, когда вы уже очень устали в клубе и когда нет смысла возвращаться " &
            "домой. В этом случае на помощь приходят варианты проживания в гостиницах в " &
            "непосредственной близости от ночного заведения. Зачастую туристы специально " &
            "приезжают" & cityPart & " для посещения того или иного ночного клуба, в этом " &
            "случае абсолютно благоразумно заранее забронировать отель рядом – в шаговой " &
            "доступности."

        Dim facts As List(Of String) = SearchResultFacts()
        If facts.Count > 0 Then
            text &= " " & WithCapitalFirst(String.Join(", ", facts)) & "."
        End If

        Return text
    End Function

    Private Function ExpoSnippetExtraText() As String
        Dim place As String = "рядом с выставочным комплексом"
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            place &= " " & ResolvedCityNamePred
        ElseIf Not String.IsNullOrEmpty(ResolvedCityName) Then
            place &= " в городе " & ResolvedCityName
        End If

        Dim text As String =
            "Посетители и участники выставочных мероприятий всегда заранее ищут жилье " & place &
            ". Обычно выставки проводятся в течение 3-7 дней. В этот период отели пользуются " &
            "высоким спросом, особенно те варианты, которые находятся совсем близко от выставки."

        Dim facts As List(Of String) = SearchResultFacts()
        If facts.Count > 0 Then
            text &= " " & WithCapitalFirst(String.Join(", ", facts)) & "."
        End If

        Return text
    End Function

    ' Лендинг аквапарка (таблица aquapark, см. HotelsDb.GetAquaParkCoordinatesWithCity), URL
    ' /{city2}/{city_id}/aqua-parks/hotels-near-aqua-park/{id} — устроен один в один с
    ' зоопарком.
    Protected ResolvedAquaParkId As Integer = 0
    Protected ResolvedAquaParkName As String = ""
    Protected ResolvedAquaParkNameInstr As String = ""
    Protected ResolvedAquaParkCategory As String = ""

    ' Слаг аквапарка в адресе. Своей колонки у таблицы нет, каталог и csstest_2 ждут для всех
    ' записей одну и ту же строку — ровно как в AquaParkHref в AquaParks.aspx.vb.
    Private Const AquaParkUrlSlug As String = "hotels-near-aqua-park"

    ' Лендинг зоопарка (таблица zoo, см. HotelsDb.GetZooCoordinatesWithCity), URL
    ' /{city2}/{city_id}/zoo/hotels-near-zoo/{id} — устроен один в один с театром.
    Protected ResolvedZooId As Integer = 0
    Protected ResolvedZooName As String = ""
    Protected ResolvedZooNameInstr As String = ""
    Protected ResolvedZooCategory As String = ""

    ' Слаг зоопарка в адресе. Своей колонки у таблицы нет, каталог и csstest_2 ждут для всех
    ' записей одну и ту же строку — ровно как в ZooHref в Zoo.aspx.vb.
    Private Const ZooUrlSlug As String = "hotels-near-zoo"

    ' Пять типов, переехавших с csstest4.aspx на Landing.aspx: ФСИН, заводы, МФЦ, мечети,
    ' парки. Устроены один в один с зоопарком — слага в таблице нет, в адресе у всех записей
    ' типа одна и та же строка, она же в константах ниже и в *Href каталогов.
    '
    ' В индексе этих страниц быть не должно (см. IsIndexExcludedPlaceType): раньше они
    ' закрывались через Disallow в robots.txt, что не работало.
    Protected ResolvedFsinId As Integer = 0
    Protected ResolvedFsinName As String = ""
    Protected ResolvedFsinNameInstr As String = ""
    Protected ResolvedFsinCategory As String = ""
    Protected ResolvedFactoryId As Integer = 0
    Protected ResolvedFactoryName As String = ""
    Protected ResolvedFactoryNameInstr As String = ""
    Protected ResolvedFactoryCategory As String = ""
    Protected ResolvedMfcId As Integer = 0
    Protected ResolvedMfcName As String = ""
    Protected ResolvedMfcNameInstr As String = ""
    Protected ResolvedMfcCategory As String = ""
    Protected ResolvedMosqueId As Integer = 0
    Protected ResolvedMosqueName As String = ""
    Protected ResolvedMosqueNameInstr As String = ""
    Protected ResolvedMosqueCategory As String = ""
    Protected ResolvedParkId As Integer = 0
    Protected ResolvedParkName As String = ""
    Protected ResolvedParkNameInstr As String = ""
    Protected ResolvedParkCategory As String = ""

    Private Const FsinUrlSlug As String = "hotels-near-fku"
    Private Const FactoryUrlSlug As String = "hotels-near-factory"
    Private Const MfcUrlSlug As String = "hotels-near-mfc"
    Private Const MosqueUrlSlug As String = "hotels-near-mosque"
    Private Const ParkUrlSlug As String = "hotels-near-park"

    ' Лендинг посольства (таблица embassy, см. HotelsDb.GetEmbassyCoordinatesWithCity), URL
    ' /{city2}/{city_id}/embassy/{embassy2}/{id}.
    '
    ' Константы слага здесь нет: у посольств он настоящий, из колонки embassy2 (так же
    ' собирает ссылку каталог — EmbassyHref в Embassies.aspx.vb), поэтому хранится в
    ' ResolvedEmbassyUrlSlug и в канонический адрес подставляется оттуда — как у клубов и
    ' стадионов.
    Protected ResolvedEmbassyId As Integer = 0
    Protected ResolvedEmbassyName As String = ""
    Protected ResolvedEmbassyUrlSlug As String = ""
    Protected ResolvedEmbassyNameInstr As String = ""
    Protected ResolvedEmbassyCategory As String = ""

    ' Лендинг ночного клуба (таблица nightclubs, см.
    ' HotelsDb.GetNightClubCoordinatesWithCity), URL
    ' /{city2}/{city_id}/night-clubs/{nightclub2}/{id}.
    '
    ' Константы слага здесь нет: у клубов он настоящий, из колонки nightclub2 (так же
    ' собирает ссылку каталог — NightClubHref в NightClubs.aspx.vb), поэтому хранится в
    ' ResolvedNightClubUrlSlug и в канонический адрес подставляется оттуда — как у стадионов
    ' и экспоцентров.
    Protected ResolvedNightClubId As Integer = 0
    Protected ResolvedNightClubName As String = ""
    Protected ResolvedNightClubUrlSlug As String = ""
    Protected ResolvedNightClubNameInstr As String = ""
    Protected ResolvedNightClubCategory As String = ""

    ' Лендинг театра (таблица theaters, см. HotelsDb.GetTheaterCoordinatesWithCity), URL
    ' /{city2}/{city_id}/theaters/hotels-near-theater/{id} — устроен один в один с ЗАГСом.
    Protected ResolvedTheaterId As Integer = 0
    Protected ResolvedTheaterName As String = ""
    Protected ResolvedTheaterNameInstr As String = ""
    Protected ResolvedTheaterCategory As String = ""

    ' Слаг театра в адресе. Своей колонки у таблицы нет, csstest_2 и каталог ждут для всех
    ' записей одну и ту же строку — ровно как в TheaterHref в Theaters.aspx.vb.
    Private Const TheaterUrlSlug As String = "hotels-near-theater"

    ' Лендинг стадиона (таблица stadiums, см. HotelsDb.GetStadiumCoordinatesWithCity), URL
    ' /{city2}/{city_id}/stadiums/{stadium2}/{id}.
    '
    ' Константы слага здесь нет: у стадионов он настоящий, из колонки stadium2 (так же
    ' собирает ссылку каталог — StadiumHref в Stadiums.aspx.vb), поэтому хранится в
    ' ResolvedStadiumUrlSlug и в канонический адрес подставляется оттуда — как у пляжей,
    ' районов и экспоцентров.
    Protected ResolvedStadiumId As Integer = 0
    Protected ResolvedStadiumName As String = ""
    Protected ResolvedStadiumUrlSlug As String = ""
    Protected ResolvedStadiumNameInstr As String = ""
    Protected ResolvedStadiumCategory As String = ""

    ' Лендинг ветки метро (таблица vetka, см. HotelsDb.GetVetkaCoordinatesWithCity), URL
    ' /{city2}/{city_id}/vetki/{vetka2}/{id}. Слаг настоящий, из колонки vetka2, поэтому
    ' хранится в ResolvedVetkaUrlSlug и в канонический адрес подставляется оттуда — как у
    ' судов и пляжей. Константы слага здесь поэтому нет.
    '
    ' Точка поиска у ветки — центр города: своих координат у линии нет, и так же её искала
    ' старая страница (csstest_2, geo=vetki -> city.lat_city/lng_city).
    Protected ResolvedVetkaId As Integer = 0
    Protected ResolvedVetkaName As String = ""
    Protected ResolvedVetkaUrlSlug As String = ""
    Protected ResolvedVetkaNamePred As String = ""

    Protected ResolvedCourtId As Integer = 0
    Protected ResolvedCourtName As String = ""
    Protected ResolvedCourtUrlSlug As String = ""
    Protected ResolvedCourtNameInstr As String = ""
    Protected ResolvedCourtCategory As String = ""

    ' Лендинг пляжа (таблица beaches, см. HotelsDb.GetBeachCoordinatesWithCity), URL
    ' /{city2}/{city_id}/beaches/{beach2}/{id}.
    '
    ' Константы слага здесь, как и у судов, нет: у пляжей он настоящий, из колонки beach2,
    ' поэтому хранится в ResolvedBeachUrlSlug и в канонический адрес подставляется оттуда.
    '
    ' Не путать с фильтром "Пляжи" на этом же лендинге (Q("beach")/SelectedBeach): там
    ' пляж — способ сдвинуть точку поиска внутри городской выдачи, а здесь он сам предмет
    ' страницы, и приходит отдельным параметром beach_id — как metro_id против metro.
    Protected ResolvedBeachId As Integer = 0
    Protected ResolvedBeachName As String = ""
    Protected ResolvedBeachUrlSlug As String = ""
    Protected ResolvedBeachNameInstr As String = ""
    Protected ResolvedBeachCategory As String = ""

    ' Лендинг района (таблица area, см. HotelsDb.GetDistrictCoordinatesWithCity), URL
    ' /{city2}/{city_id}/area/{area2}/{id}.
    '
    ' Слаг настоящий, из колонки area2, поэтому хранится в ResolvedDistrictUrlSlug — как у
    ' пляжей и судов, а не константой в коде.
    '
    ' Район стоит особняком среди остальных типов: заголовок и сниппет у него свои, не через
    ' BuildPlaceTitleBase/BuildPlaceSnippetLine. "Гостиницы рядом с районом Арбат" — не то,
    ' что человек ищет; правильно "Гостиницы в районе Арбат", как это и было на старой
    ' странице (csstest_2: 'Отели в районе ' + area.area + ' ' + city_pred). Падежная
    ' колонка для этого не нужна: после "в районе" название стоит в именительном.
    '
    ' Не путать с фильтром "Районы" на этом же лендинге (Q("district")/SelectedDistrict):
    ' там район — способ сдвинуть точку поиска внутри городской выдачи, а здесь он сам
    ' предмет страницы, и приходит отдельным параметром area_id.
    Protected ResolvedDistrictId As Integer = 0
    Protected ResolvedDistrictName As String = ""
    Protected ResolvedDistrictUrlSlug As String = ""

    Protected ResolvedPlaceAddress As String = ""
    Protected ResolvedPlaceKindGenitive As String = ""
    ' Страна/регион города (city.country/city.part) — для расширенных хлебных крошек:
    ' Каталог стран → страна → регион → город(/улица). 0/"" — если город не привязан
    ' к стране/региону в БД (тогда эти уровни просто не выводятся, см. RenderBreadcrumbs).
    Protected ResolvedCountryId As Integer = 0
    Protected ResolvedCountryName As String = ""
    Protected ResolvedCountryUrl As String = ""
    Protected ResolvedPartId As Integer = 0
    Protected ResolvedPartName As String = ""
    ' Район города (part_area.part_area через city.part_area_id) — для заголовка/описания
    ' страницы. "" — у города нет района в БД (не блокирует показ страницы).
    Protected ResolvedPartAreaName As String = ""
    ' Координаты точки поиска (центр улицы/города из БД, см. coords в Page_Load) — для
    ' window.temp (карта, см. MapTempJson). В отличие от Search_yandex.aspx, здесь их
    ' негде взять из query string (в адресе только city2/frend_url, не lat/lng).
    Protected ResolvedLat As Double = 0
    Protected ResolvedLng As Double = 0
    ' Центр города — отдельно от точки поиска. Точкой может быть метро, район, пляж или
    ' улица, а подпись в карточке обещает расстояние именно до центра города, поэтому
    ' координаты берутся у города (GetCityCenter по ResolvedCityId), а не у coords.
    Protected CityCenterLat As Double = 0
    Protected CityCenterLng As Double = 0
    Protected HasCityCenter As Boolean = False

    ' Лендинг ищет на сутки вперёд для ОДНОГО взрослого — эти же числа идут и в подпись
    ' рядом с ценой (см. StayTermsLine), чтобы обещание в карточке не разошлось с тем, что
    ' страница реально запрашивает у Яндекса (см. BindYandexFilteredResults), и с тем, что
    ' уходит в партнёрскую ссылку (HotelsFormat.EnrichBigDataHotelUrl — там то же число).
    '
    ' Было двое. Решение владельца: карточка показывает цену за ночь на одного, и столько
    ' же гостей уходит к партнёру — иначе человек видел бы у нас одну цену, а на Яндексе
    ' другую. Свой выбор посетителя это не трогает: ?adults= из адреса всегда сильнее
    ' (см. SelectedAdults).
    Protected Const StayNights As Integer = 1
    Protected Const StayAdults As Integer = 1
    ' geo_id Яндекс Путешествий для города/улицы лендинга (см. ResolveLandingGeoId) — нужен
    ' только чтобы карта могла дозагружать отели с Яндекса при зуме/перемещении (MapMove.ashx,
    ' см. MapTempJson); сама страница по-прежнему рендерится из bigdata, без живого поиска.
    Protected LandingGeoId As Integer = 0
    ' Живой поиск через API Яндекса вместо локальной bigdata-выдачи — включается только когда
    ' среди фильтров есть звёзды и/или цена (см. ShouldUseLiveYandexSearch): это единственные
    ' два фильтра лендинга, которые один в один совместимы с параметрами hotels/search API.
    ' Тип размещения/удобства здесь взяты из словаря bigdata и не совпадают со словарём Яндекса
    ' (свой accomm_type/флаги, без готового соответствия) — если бы они были отмечены
    ' одновременно со звёздами/ценой, тихо не сработали бы в живом запросе, поэтому в этом
    ' случае вместо переключения остаёмся на обычной локальной выдаче (см. Page_Load).
    Protected LandingYandexActive As Boolean = False

    ''' <summary>
    ''' Живой список отложен до AJAX: страница отдана со скелетоном, запрос в hotels/search
    ''' делает landing.js сразу после загрузки (см. Page_Load и Landing.aspx).
    ''' </summary>
    Protected LandingLiveDeferred As Boolean = False

    ''' <summary>
    ''' Диагностика живого поиска: включается ?debug=1 в адресе (как на /online), показывает
    ''' параметры запроса и сырой ответ hotels/search. Отладочный блок — в конце выдачи.
    ''' </summary>
    Protected ShowYandexDebug As Boolean = False
    Protected YandexDebugText As String = ""
    Protected YandexDebugSteps As String = ""

    ''' <summary>Лендинг конкретной точки (улица, метро, вокзал…), а не города — см. isSpecificPoint.</summary>
    Protected LandingIsPoint As Boolean = False
    Protected YandexResults As New List(Of YandexHotel)

    ''' <summary>
    ''' Гостиницы для блока «Гостиницы на этой улице»: на улично лендинге их адрес
    ''' содержит название этой улицы. Заполняется по всей выдаче (не только текущей
    ''' странице) — для статики и из полного YandexResults для живой выдачи; блок
    ''' показывается над основным списком (см. Landing.aspx).
    ''' </summary>
    Protected StreetMatchedHotels As New List(Of YandexHotel)()
    Protected YandexErrorMessage As String = ""
    Protected CurrentPageNumber As Integer = 1
    Protected TotalPagesCount As Integer = 1
    Protected HasPrevPage As Boolean = False
    Protected HasNextPage As Boolean = False
    ' Для h1 обычного городского лендинга (см. BuildPlainCityH1Base) — результат последнего
    ' вызова BindResults: сколько всего найдено, минимальная цена среди отелей текущей страницы
    ' выдачи (не среди вообще всех найденных — второй round-trip за MIN(price) по всей
    ' выдаче ради одной цифры в h1 не оправдан; для первой страницы с сортировкой по
    ' умолчанию это уже достаточно представительная цифра) и радиус, на котором реально
    ' остановился пошаговый поиск (usp_LandingHotelSearch, LandingSearchResult.
    ' EffectiveRadiusKm) — НЕ запрошенный/дефолтный максимум (?radius=), а факт: он может
    ' быть меньше, если нужное число отелей набралось раньше. 0, если процедура на сервере
    ' ещё не возвращает это значение — тогда h1 просто не упоминает радиус.
    ' Ближайшие города, где гостиницы есть, — заполняется только когда выдача пуста
    ' (см. BindResults). Пустой список — блок не показывается.
    Protected NearbyCitiesWithHotels As New List(Of HotelsDb.NearbyCityWithHotels)

    Protected ResolvedEffectiveRadiusKm As Double = 0
    Protected ResolvedHotelsFoundCount As Integer = 0
    Protected ResolvedMinPriceFound As Decimal? = Nothing
    ' Минимум в зоне до 3 км от центра — только для FAQ «где дешевле в центре» городского лендинга.
    Protected ResolvedMinPrice3KmFound As Decimal? = Nothing
    ' Глобальные агрегаты из result set 3 usp_LandingHotelSearch — для живой сводки под H1
    ' на bigdata-выдаче. Это вся отфильтрованная выборка, а не только текущая страница.
    Protected ResolvedAverageRating As Double? = Nothing
    Protected ResolvedCheapestHotelType As String = ""
    Protected ResolvedCheapestHotelName As String = ""
    Protected ResolvedNearestHotelType As String = ""
    Protected ResolvedNearestHotelName As String = ""
    Protected ResolvedNearestDistanceKm As Double? = Nothing
    Protected ResolvedNearestLatitude As Double? = Nothing
    Protected ResolvedNearestLongitude As Double? = Nothing
    Protected ResolvedNearestPriceFound As Decimal? = Nothing
    ' Есть ли среди отелей текущей страницы выдачи хотя бы один, чей адрес (BigDataHotel.Address —
    ' "formatted" из addresses_json, содержит город как подстроку, если отель реально в нём
    ' находится, см. пример адреса "Свердловская область, Екатеринбург, ...") реально содержит
    ' искомый город. Если нет — радиус пришлось раздвигать так далеко, что все найденные отели
    ' на самом деле в других населённых пунктах; тогда заголовок честно пишет "рядом с {город}"
    ' вместо "в {городе}" (см. BuildPageTitleFallback/BuildPlainCityH1Base). По умолчанию True
    ' (обычная формулировка), пока BindResults не решит иначе — так безопаснее, если по какой-то
    ' причине проверка не отработает (например, гостиниц вообще не найдено — тогда это отдельный
    ' сценарий "Отели не найдены", а не про формулировку заголовка).
    Protected ResolvedAnyHotelInCity As Boolean = True
    ' Временная диагностика (см. HotelsCommon.LandingSearchResult.ElapsedMs): суммарное время
    ' выполнения usp_LandingHotelSearch, замеренное на сервере сайта, а не в SSMS с рабочего
    ' места разработчика. Выводится HTML-комментарием внизу страницы — уберите после диагностики.
    Protected SqlElapsedMs As Long = 0

    ' Время работы страницы на сервере — от начала Page_Load до момента, когда разметка
    ' дошла до комментария внизу (см. Landing.aspx). Нужно для замера скорости: SQL-время
    ' рядом показывает только долю процедуры поиска, а это — всё остальное вместе с ней.
    Private ReadOnly PageTimer As Stopwatch = Stopwatch.StartNew()

    ' После первого полного ответа городскую страницу можно отдавать уже готовым HTML:
    ' поисковая выдача закэширована на 5 минут, но сборка разметки каждый раз занимает
    ' десятки миллисекунд. Кэшируем только чистый GET канонического города без входа,
    ' без cookie-вида карточек и без служебных параметров. Кэш живёт в памяти процесса.
    ' Как и у кэша HotelPage, метка времени в /px.gif (только для клиентов без JS)
    ' застывает на время жизни копии — для обычных посетителей с JS это не важно.
    Private Const LandingHtmlCacheSeconds As Integer = 300
    Private _landingHtmlCacheKey As String = Nothing
    Private _landingHtmlCacheHit As Boolean = False
    Private _landingHtmlCacheHtml As String = Nothing

    Private Function GetLandingHtmlCacheKey() As String
        If Not String.Equals(Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) Then Return Nothing
        ' После Rewrite Request.Url/QueryString — это уже Landing.aspx с внутренними
        ' s_city/city2. Настоящий адрес посетителя лежит в HTTP_X_ORIGINAL_URL (или
        ' RawUrl, если пришли прямо на файл); кэшируем только чистый исходный путь.
        Dim original As String = Request.ServerVariables("HTTP_X_ORIGINAL_URL")
        If String.IsNullOrEmpty(original) Then original = Request.RawUrl
        If String.IsNullOrEmpty(original) Then Return Nothing
        If original.IndexOf("?"c) >= 0 OrElse original.IndexOf("#"c) >= 0 Then Return Nothing
        If Q("nocache") = "1" OrElse Q("debug") = "1" OrElse Q("challenge") = "1" Then Return Nothing
        ' Вошедшему посетителю шапка рисует букву его почты — общий HTML ему отдавать нельзя.
        If Request.Cookies(Accounts.AuthCookieName) IsNot Nothing Then Return Nothing
        ' Вид карточек — единственный серверный cookie-вариант этой страницы. Нестандартный
        ' или неизвестный вариант просто не кэшируем, чтобы не смешать сетку и список.
        If Request.Cookies("hotelCardView") IsNot Nothing Then Return Nothing
        If Not Regex.IsMatch(original, "^/[a-z0-9_-]+/[0-9]+$", RegexOptions.IgnoreCase) Then Return Nothing
        ' v4: 01.01.2027 унифицирован <title> городского лендинга («Отели в … — от N ₽»);
        ' готовый HTML v3 с прежним title до истечения TTL не отдаётся.
        Return "landing_city_html_v4|" & Request.Url.Host.ToLowerInvariant() & "|" & original.ToLowerInvariant()
    End Function

    Protected Overrides Sub Render(writer As HtmlTextWriter)
        If _landingHtmlCacheHit Then
            writer.Write(_landingHtmlCacheHtml)
            Return
        End If
        If _landingHtmlCacheKey Is Nothing OrElse Response.StatusCode <> 200 Then
            MyBase.Render(writer)
            Return
        End If

        Try
            Dim buffer As New StringBuilder()
            Using sw As New StringWriter(buffer)
                Using htmlWriter As New HtmlTextWriter(sw)
                    MyBase.Render(htmlWriter)
                    htmlWriter.Flush()
                End Using
                Dim html As String = buffer.ToString()
                If html.Length > 0 Then
                    HttpRuntime.Cache.Insert(_landingHtmlCacheKey, html, Nothing,
                                             DateTime.UtcNow.AddSeconds(LandingHtmlCacheSeconds),
                                             System.Web.Caching.Cache.NoSlidingExpiration,
                                             System.Web.Caching.CacheItemPriority.Normal, Nothing)
                End If
                writer.Write(html)
            End Using
        Catch
            ' Кэш не должен ломать ответ: при ошибке буферизации отдаём страницу обычным путём.
            MyBase.Render(writer)
        End Try
    End Sub

    Protected ReadOnly Property PageElapsedMs As Long
        Get
            Return PageTimer.ElapsedMilliseconds
        End Get
    End Property
    Protected PrevPageUrl As String = "#"
    Protected NextPageUrl As String = "#"
    ' Звёзды/типы, которые реально встречаются в текущей выдаче (bigdata) — чекбоксы строятся
    ' по этим спискам, а не по полному статичному справочнику (та же логика, что на Search_yandex.aspx).
    Protected AvailableStars As New List(Of Integer)
    Protected AvailableTypes As New List(Of String)
    ' Количество гостиниц на каждое значение AvailableStars/AvailableTypes — см.
    ' HotelsDb.SearchLandingHotelsPage/LandingSearchResult (fix_usp_LandingHotelSearch_facet_counts.sql).
    Private AvailableStarCounts As New Dictionary(Of Integer, Integer)
    Private AvailableTypeCounts As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
    ' Станции метро текущего города (см. HotelsDb.GetMetroStationsForCity) — пустой список,
    ' если таблицы metro нет в БД или для этого города нет ни одной станции; в этом случае
    ' сам фильтр "Метро" в сайдбаре не выводится (см. Landing.aspx).
    Protected AvailableMetroStations As New List(Of HotelsDb.MetroStation)
    ' Районы текущего города (см. HotelsDb.GetDistrictsForCity) — та же роль, что у
    ' AvailableMetroStations, только для вкладки "Районы" той же модалки #locationModal.
    Protected AvailableDistricts As New List(Of HotelsDb.CityDistrict)
    ' Пляжи текущего города (см. HotelsDb.GetBeachesForCity) — та же роль, только для вкладки
    ' "Пляжи" той же модалки #locationModal.
    Protected AvailableBeaches As New List(Of HotelsDb.BeachInfo)
    ' Ссылки на непустые каталоги гео-объектов этого города (Malls/Science/Zoo/Metro/...,
    ' см. HotelsDb.GetAvailableCatalogsForCity). Списком целиком не выводятся: внизу страницы
    ' стоят только три раздела (метро, районы, пляжи, см. CatalogSectionLinks) — для
    ' внутренней перелинковки, иначе эти каталоги не достижимы кликами с сайта (SEO).
    ' Остальные типы отсюда идут в перечисление в title/description (CatalogSummaryPhrase).
    Protected CityCatalogLinks As New List(Of HotelsDb.CityCatalogLink)
    ' Станция/район/пляж, выбранные в URL (Q("metro")/Q("district")/Q("beach"), значение — id,
    ' см. Page_Load) — Nothing, если фильтр не задан или id не найден в Available*. Используются
    ' и для переопределения точки поиска (effectiveLat/effectiveLng), и для подписи на кнопках-
    ' открывашках модалки (SelectedMetroLabel/SelectedDistrictLabel/SelectedBeachLabel ниже).
    Protected SelectedMetroStation As HotelsDb.MetroStation = Nothing
    Protected SelectedDistrict As HotelsDb.CityDistrict = Nothing
    Protected SelectedBeach As HotelsDb.BeachInfo = Nothing

    ' Ключи удобств, реально встречающихся в текущем радиусе поиска — сравнение без учёта
    ' регистра (в БД встречаются варианты написания вроде "TV in room").
    Private AvailableAmenityKeySet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    ' Количество гостиниц на каждый ключ AvailableAmenityKeySet — см. AvailableStarCounts выше.
    Private AvailableAmenityCounts As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)

    Private ReadOnly QueryOverrides As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        _landingHtmlCacheKey = GetLandingHtmlCacheKey()
        If _landingHtmlCacheKey IsNot Nothing Then
            Dim cachedHtml As String = TryCast(HttpRuntime.Cache(_landingHtmlCacheKey), String)
            If cachedHtml IsNot Nothing Then
                _landingHtmlCacheHit = True
                _landingHtmlCacheHtml = cachedHtml
                Response.ContentType = "text/html; charset=utf-8"
                Return
            End If
        End If

        ' Замер холодной загрузки: с nocache=1 в адресе страница собирается, будто кэш
        ' приложения пуст (справочники, фото, заголовки читаются из базы заново — см.
        ' CacheGet в HotelsCommon.vb), и ответ помечается как не подлежащий сохранению,
        ' чтобы его не отдал по памяти ни браузер, ни прокси, ни кэш IIS. Без этого
        ' параметра — обычная страница, ничего не меняется.
        If Q("nocache") = "1" Then
            Response.Cache.SetCacheability(HttpCacheability.NoCache)
            Response.Cache.SetNoStore()
            Response.Cache.SetExpires(DateTime.UtcNow.AddDays(-1))
        End If

        Dim streetIdRaw As String = Q("street_id")
        Dim hasStreetId As Boolean = Not String.IsNullOrEmpty(streetIdRaw)
        Dim vokIdRaw As String = Q("vok_id")
        Dim hasVokId As Boolean = Not String.IsNullOrEmpty(vokIdRaw)
        Dim metroIdRaw As String = Q("metro_id")
        Dim hasMetroId As Boolean = Not String.IsNullOrEmpty(metroIdRaw)
        Dim scienceIdRaw As String = Q("science_id")
        Dim hasScienceId As Boolean = Not String.IsNullOrEmpty(scienceIdRaw)
        Dim museumIdRaw As String = Q("museum_id")
        Dim hasMuseumId As Boolean = Not String.IsNullOrEmpty(museumIdRaw)
        Dim hospitalIdRaw As String = Q("hospital_id")
        Dim hasHospitalId As Boolean = Not String.IsNullOrEmpty(hospitalIdRaw)
        Dim mallIdRaw As String = Q("mall_id")
        Dim hasMallId As Boolean = Not String.IsNullOrEmpty(mallIdRaw)
        Dim hallIdRaw As String = Q("hall_id")
        Dim hasHallId As Boolean = Not String.IsNullOrEmpty(hallIdRaw)
        Dim agencyIdRaw As String = Q("agency_id")
        Dim hasAgencyId As Boolean = Not String.IsNullOrEmpty(agencyIdRaw)
        Dim eduIdRaw As String = Q("edu_id")
        Dim hasEduId As Boolean = Not String.IsNullOrEmpty(eduIdRaw)
        Dim stationIdRaw As String = Q("station_id")
        Dim hasStationId As Boolean = Not String.IsNullOrEmpty(stationIdRaw)
        Dim voenkomatIdRaw As String = Q("voenkomat_id")
        Dim hasVoenkomatId As Boolean = Not String.IsNullOrEmpty(voenkomatIdRaw)
        Dim complexIdRaw As String = Q("complex_id")
        Dim hasComplexId As Boolean = Not String.IsNullOrEmpty(complexIdRaw)
        Dim bathhouseIdRaw As String = Q("bathhouse_id")
        Dim hasBathhouseId As Boolean = Not String.IsNullOrEmpty(bathhouseIdRaw)
        Dim courtIdRaw As String = Q("court_id")
        Dim hasCourtId As Boolean = Not String.IsNullOrEmpty(courtIdRaw)
        Dim restaurantIdRaw As String = Q("restaurant_id")
        Dim hasRestaurantId As Boolean = Not String.IsNullOrEmpty(restaurantIdRaw)
        Dim beachIdRaw As String = Q("beach_id")
        Dim hasBeachId As Boolean = Not String.IsNullOrEmpty(beachIdRaw)
        Dim areaIdRaw As String = Q("area_id")
        Dim hasAreaId As Boolean = Not String.IsNullOrEmpty(areaIdRaw)
        Dim churchIdRaw As String = Q("church_id")
        Dim hasChurchId As Boolean = Not String.IsNullOrEmpty(churchIdRaw)
        Dim zagsIdRaw As String = Q("zags_id")
        Dim hasZagsId As Boolean = Not String.IsNullOrEmpty(zagsIdRaw)
        Dim vetkaIdRaw As String = Q("vetka_id")
        Dim hasVetkaId As Boolean = Not String.IsNullOrEmpty(vetkaIdRaw)
        Dim expoIdRaw As String = Q("expo_id")
        Dim hasExpoId As Boolean = Not String.IsNullOrEmpty(expoIdRaw)
        Dim stadiumIdRaw As String = Q("stadium_id")
        Dim hasStadiumId As Boolean = Not String.IsNullOrEmpty(stadiumIdRaw)
        Dim theaterIdRaw As String = Q("theater_id")
        Dim hasTheaterId As Boolean = Not String.IsNullOrEmpty(theaterIdRaw)
        Dim nightClubIdRaw As String = Q("nightclub_id")
        Dim hasNightClubId As Boolean = Not String.IsNullOrEmpty(nightClubIdRaw)
        Dim embassyIdRaw As String = Q("embassy_id")
        Dim hasEmbassyId As Boolean = Not String.IsNullOrEmpty(embassyIdRaw)
        Dim zooIdRaw As String = Q("zoo_id")
        Dim hasZooId As Boolean = Not String.IsNullOrEmpty(zooIdRaw)
        Dim fsinIdRaw As String = Q("fsin_id")
        Dim hasFsinId As Boolean = Not String.IsNullOrEmpty(fsinIdRaw)
        Dim factoryIdRaw As String = Q("factory_id")
        Dim hasFactoryId As Boolean = Not String.IsNullOrEmpty(factoryIdRaw)
        Dim mfcIdRaw As String = Q("mfc_id")
        Dim hasMfcId As Boolean = Not String.IsNullOrEmpty(mfcIdRaw)
        Dim mosqueIdRaw As String = Q("mosque_id")
        Dim hasMosqueId As Boolean = Not String.IsNullOrEmpty(mosqueIdRaw)
        Dim parkIdRaw As String = Q("park_id")
        Dim hasParkId As Boolean = Not String.IsNullOrEmpty(parkIdRaw)
        Dim aquaParkIdRaw As String = Q("aquapark_id")
        Dim hasAquaParkId As Boolean = Not String.IsNullOrEmpty(aquaParkIdRaw)

        Dim streetId As Integer = 0
        If hasStreetId AndAlso Not Integer.TryParse(streetIdRaw, streetId) Then
            ErrorMessage = "Некорректный параметр street_id в адресе страницы."
            Return
        End If

        Dim vokId As Integer = 0
        If hasVokId AndAlso Not Integer.TryParse(vokIdRaw, vokId) Then
            ErrorMessage = "Некорректный параметр vok_id в адресе страницы."
            Return
        End If

        Dim metroId As Integer = 0
        If hasMetroId AndAlso Not Integer.TryParse(metroIdRaw, metroId) Then
            ErrorMessage = "Некорректный параметр metro_id в адресе страницы."
            Return
        End If

        Dim scienceId As Integer = 0
        If hasScienceId AndAlso Not Integer.TryParse(scienceIdRaw, scienceId) Then
            ErrorMessage = "Некорректный параметр science_id в адресе страницы."
            Return
        End If

        Dim museumId As Integer = 0
        If hasMuseumId AndAlso Not Integer.TryParse(museumIdRaw, museumId) Then
            ErrorMessage = "Некорректный параметр museum_id в адресе страницы."
            Return
        End If

        Dim hospitalId As Integer = 0
        If hasHospitalId AndAlso Not Integer.TryParse(hospitalIdRaw, hospitalId) Then
            ErrorMessage = "Некорректный параметр hospital_id в адресе страницы."
            Return
        End If

        Dim mallId As Integer = 0
        If hasMallId AndAlso Not Integer.TryParse(mallIdRaw, mallId) Then
            ErrorMessage = "Некорректный параметр mall_id в адресе страницы."
            Return
        End If

        Dim hallId As Integer = 0
        If hasHallId AndAlso Not Integer.TryParse(hallIdRaw, hallId) Then
            ErrorMessage = "Некорректный параметр hall_id в адресе страницы."
            Return
        End If

        Dim agencyId As Integer = 0
        If hasAgencyId AndAlso Not Integer.TryParse(agencyIdRaw, agencyId) Then
            ErrorMessage = "Некорректный параметр agency_id в адресе страницы."
            Return
        End If

        Dim eduId As Integer = 0
        If hasEduId AndAlso Not Integer.TryParse(eduIdRaw, eduId) Then
            ErrorMessage = "Некорректный параметр edu_id в адресе страницы."
            Return
        End If

        Dim stationId As Integer = 0
        If hasStationId AndAlso Not Integer.TryParse(stationIdRaw, stationId) Then
            ErrorMessage = "Некорректный параметр station_id в адресе страницы."
            Return
        End If

        Dim voenkomatId As Integer = 0
        If hasVoenkomatId AndAlso Not Integer.TryParse(voenkomatIdRaw, voenkomatId) Then
            ErrorMessage = "Некорректный параметр voenkomat_id в адресе страницы."
            Return
        End If

        Dim complexId As Integer = 0
        If hasComplexId AndAlso Not Integer.TryParse(complexIdRaw, complexId) Then
            ErrorMessage = "Некорректный параметр complex_id в адресе страницы."
            Return
        End If

        Dim bathhouseId As Integer = 0
        If hasBathhouseId AndAlso Not Integer.TryParse(bathhouseIdRaw, bathhouseId) Then
            ErrorMessage = "Некорректный параметр bathhouse_id в адресе страницы."
            Return
        End If

        Dim courtId As Integer = 0
        If hasCourtId AndAlso Not Integer.TryParse(courtIdRaw, courtId) Then
            ErrorMessage = "Некорректный параметр court_id в адресе страницы."
            Return
        End If

        Dim restaurantId As Integer = 0
        If hasRestaurantId AndAlso Not Integer.TryParse(restaurantIdRaw, restaurantId) Then
            ErrorMessage = "Некорректный параметр restaurant_id в адресе страницы."
            Return
        End If

        Dim beachId As Integer = 0
        If hasBeachId AndAlso Not Integer.TryParse(beachIdRaw, beachId) Then
            ErrorMessage = "Некорректный параметр beach_id в адресе страницы."
            Return
        End If

        Dim areaId As Integer = 0
        If hasAreaId AndAlso Not Integer.TryParse(areaIdRaw, areaId) Then
            ErrorMessage = "Некорректный параметр area_id в адресе страницы."
            Return
        End If

        Dim churchId As Integer = 0
        If hasChurchId AndAlso Not Integer.TryParse(churchIdRaw, churchId) Then
            ErrorMessage = "Некорректный параметр church_id в адресе страницы."
            Return
        End If

        Dim zagsId As Integer = 0
        If hasZagsId AndAlso Not Integer.TryParse(zagsIdRaw, zagsId) Then
            ErrorMessage = "Некорректный параметр zags_id в адресе страницы."
            Return
        End If

        Dim expoId As Integer = 0
        If hasExpoId AndAlso Not Integer.TryParse(expoIdRaw, expoId) Then
            ErrorMessage = "Некорректный параметр expo_id в адресе страницы."
            Return
        End If

        Dim stadiumId As Integer = 0
        If hasStadiumId AndAlso Not Integer.TryParse(stadiumIdRaw, stadiumId) Then
            ErrorMessage = "Некорректный параметр stadium_id в адресе страницы."
            Return
        End If

        Dim theaterId As Integer = 0
        If hasTheaterId AndAlso Not Integer.TryParse(theaterIdRaw, theaterId) Then
            ErrorMessage = "Некорректный параметр theater_id в адресе страницы."
            Return
        End If

        Dim nightClubId As Integer = 0
        If hasNightClubId AndAlso Not Integer.TryParse(nightClubIdRaw, nightClubId) Then
            ErrorMessage = "Некорректный параметр nightclub_id в адресе страницы."
            Return
        End If

        Dim embassyId As Integer = 0
        If hasEmbassyId AndAlso Not Integer.TryParse(embassyIdRaw, embassyId) Then
            ErrorMessage = "Некорректный параметр embassy_id в адресе страницы."
            Return
        End If

        Dim zooId As Integer = 0
        If hasZooId AndAlso Not Integer.TryParse(zooIdRaw, zooId) Then
            ErrorMessage = "Некорректный параметр zoo_id в адресе страницы."
            Return
        End If

        Dim fsinId As Integer = 0
        If hasFsinId AndAlso Not Integer.TryParse(fsinIdRaw, fsinId) Then
            ErrorMessage = "Некорректный параметр fsin_id в адресе страницы."
            Return
        End If

        Dim factoryId As Integer = 0
        If hasFactoryId AndAlso Not Integer.TryParse(factoryIdRaw, factoryId) Then
            ErrorMessage = "Некорректный параметр factory_id в адресе страницы."
            Return
        End If

        Dim mfcId As Integer = 0
        If hasMfcId AndAlso Not Integer.TryParse(mfcIdRaw, mfcId) Then
            ErrorMessage = "Некорректный параметр mfc_id в адресе страницы."
            Return
        End If

        Dim mosqueId As Integer = 0
        If hasMosqueId AndAlso Not Integer.TryParse(mosqueIdRaw, mosqueId) Then
            ErrorMessage = "Некорректный параметр mosque_id в адресе страницы."
            Return
        End If

        Dim parkId As Integer = 0
        If hasParkId AndAlso Not Integer.TryParse(parkIdRaw, parkId) Then
            ErrorMessage = "Некорректный параметр park_id в адресе страницы."
            Return
        End If

        Dim aquaParkId As Integer = 0
        If hasAquaParkId AndAlso Not Integer.TryParse(aquaParkIdRaw, aquaParkId) Then
            ErrorMessage = "Некорректный параметр aquapark_id в адресе страницы."
            Return
        End If

        Dim vetkaId As Integer = 0
        If hasVetkaId AndAlso Not Integer.TryParse(vetkaIdRaw, vetkaId) Then
            ErrorMessage = "Некорректный параметр vetka_id в адресе страницы."
            Return
        End If

        Dim coords As GeoPoint

        If hasVokId Then
            ' /{city2}/{city_id}/vokzal/{vok2}/{vok_id} — тот же приём, что у street_id ниже,
            ' только источник координат/города — таблица vok (см.
            ' GetVokzalCoordinatesWithCity), не street.
            coords = HotelsDb.GetVokzalCoordinatesWithCity(vokId)
            If coords Is Nothing Then
                ErrorMessage = "Вокзал с vok_id=" & vokId & " не найден в базе данных."
                Return
            End If

            ResolvedVokId = vokId
            ResolvedVokName = coords.VokName
            ResolvedVokNamePred = coords.VokNamePrepositional
            ResolvedVokUrlSlug = coords.VokUrlSlug
            ResolvedVokType = coords.VokType
            VokPageTitle = coords.VokTitle
            VokPageH1 = coords.VokH1
            VokSnipetLine = coords.VokSnipet
            ResolvedVokMetroNearJson = coords.VokMetroNearJson
            ResolvedVokStreetNearJson = coords.VokStreetNearJson
            ResolvedVokMallsNearJson = coords.VokMallsNearJson
            ResolvedVokVokNearJson = coords.VokVokNearJson
        ElseIf hasStreetId Then
            ' Один запрос (с JOIN на city) и с кэшем вместо двух отдельных round-trip'ов
            ' (GetStreetCoordinates + GetCityNameByStreetId) на каждый заход на лендинг.
            coords = HotelsDb.GetStreetCoordinatesWithCity(streetId)
            If coords Is Nothing Then
                ErrorMessage = "Улица с street_id=" & streetId & " не найдена в базе данных."
                Return
            End If

            ResolvedStreetName = coords.StreetName
            ResolvedStreetNamePred = coords.StreetNamePrepositional
            ResolvedStreetUrl = coords.StreetUrlSlug
            ResolvedStreetId = streetId
        ElseIf hasMetroId Then
            ' /{city2}/{city_id}/metro/{slug}/{metro_id} — тот же приём, что у street_id/vok_id,
            ' только источник координат/города — таблица metro (см.
            ' GetMetroStationCoordinatesWithCity).
            coords = HotelsDb.GetMetroStationCoordinatesWithCity(metroId)
            If coords Is Nothing Then
                ErrorMessage = "Станция метро с metro_id=" & metroId & " не найдена в базе данных."
                Return
            End If

            ResolvedMetroId = metroId
            ResolvedMetroName = coords.MetroName
            ResolvedMetroSlug = coords.MetroSlug
        ElseIf hasScienceId Then
            ' /{city2}/{city_id}/science/hotels-near-science/{science_id} — тот же приём, что у
            ' street_id/vok_id/metro_id, источник координат и города — таблица science.
            coords = HotelsDb.GetScienceCoordinatesWithCity(scienceId)
            If coords Is Nothing Then
                ErrorMessage = "Научный центр с science_id=" & scienceId & " не найден в базе данных."
                Return
            End If

            ResolvedScienceId = scienceId
            ResolvedScienceName = coords.ScienceName
            ResolvedScienceNameInstr = coords.PlaceNameInstrumental
            ResolvedScienceCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "научного центра"
            ResolvedScienceMetroNearJson = coords.ScienceMetroNearJson
            ResolvedScienceVokNearJson = coords.ScienceVokNearJson
            ResolvedScienceStreetNearJson = coords.ScienceStreetNearJson
        ElseIf hasMuseumId Then
            ' /{city2}/{city_id}/museums/hotels-near-museum/{museum_id} — та же схема, что у
            ' научного центра, источник координат и города — таблица museums.
            coords = HotelsDb.GetMuseumCoordinatesWithCity(museumId)
            If coords Is Nothing Then
                ErrorMessage = "Музей с museum_id=" & museumId & " не найден в базе данных."
                Return
            End If

            ResolvedMuseumId = museumId
            ResolvedMuseumName = coords.MuseumName
            ResolvedMuseumNameInstr = coords.PlaceNameInstrumental
            ResolvedMuseumCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "музея"
        ElseIf hasHospitalId Then
            ' /{city2}/{city_id}/city-clinical-hospitals/hotels-city-clinical-hospital/{id} —
            ' та же схема, что у музея, источник координат и города — таблица clinical_hospitals.
            coords = HotelsDb.GetClinicalHospitalCoordinatesWithCity(hospitalId)
            If coords Is Nothing Then
                ErrorMessage = "Больница с hospital_id=" & hospitalId & " не найдена в базе данных."
                Return
            End If

            ResolvedHospitalId = hospitalId
            ResolvedHospitalName = coords.ClinicalHospitalName
            ResolvedHospitalNameInstr = coords.PlaceNameInstrumental
            ResolvedHospitalCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "больницы"
        ElseIf hasMallId Then
            ' /{city2}/{city_id}/malls/hotels-near-mall/{mall_id} — та же схема, что у музея,
            ' источник координат и города — таблица torg_center.
            coords = HotelsDb.GetMallCoordinatesWithCity(mallId)
            If coords Is Nothing Then
                ErrorMessage = "Торговый центр с mall_id=" & mallId & " не найден в базе данных."
                Return
            End If

            ResolvedMallId = mallId
            ResolvedMallName = coords.MallName
            ResolvedMallNameInstr = coords.PlaceNameInstrumental
            ResolvedMallCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "торгового центра"
        ElseIf hasHallId Then
            ' /{city2}/{city_id}/concert-halls/hotels-near-concert-hall/{hall_id} — та же схема,
            ' что у музея, источник координат и города — таблица concerthalls.
            coords = HotelsDb.GetConcertHallCoordinatesWithCity(hallId)
            If coords Is Nothing Then
                ErrorMessage = "Концертный зал с hall_id=" & hallId & " не найден в базе данных."
                Return
            End If

            ResolvedHallId = hallId
            ResolvedHallName = coords.ConcertHallName
            ResolvedHallNameInstr = coords.PlaceNameInstrumental
            ResolvedHallCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "концертного зала"
        ElseIf hasAgencyId Then
            ' /{city2}/{city_id}/government-agencies/hotels-near-government-agency/{agency_id} —
            ' та же схема, что у музея, источник координат и города — таблица government.
            coords = HotelsDb.GetGovernmentAgencyCoordinatesWithCity(agencyId)
            If coords Is Nothing Then
                ErrorMessage = "Госучреждение с agency_id=" & agencyId & " не найдено в базе данных."
                Return
            End If

            ResolvedAgencyId = agencyId
            ResolvedAgencyName = coords.GovernmentAgencyName
            ResolvedAgencyNameInstr = coords.PlaceNameInstrumental
            ResolvedAgencyCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "учреждения"
        ElseIf hasEduId Then
            ' /{city2}/{city_id}/edu/hotels-near-university/{edu_id} — та же схема, что у музея,
            ' источник координат и города — таблица edu_export.
            coords = HotelsDb.GetEduCoordinatesWithCity(eduId)
            If coords Is Nothing Then
                ErrorMessage = "Учебное заведение с edu_id=" & eduId & " не найдено в базе данных."
                Return
            End If

            ResolvedEduId = eduId
            ResolvedEduName = coords.EduName
            ResolvedEduNameInstr = coords.PlaceNameInstrumental
            ResolvedEduCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "учебного заведения"
        ElseIf hasStationId Then
            ' /{city2}/{city_id}/bus-stations/hotels-near-bus-station/{station_id} — та же
            ' схема, что у музея, источник координат и города — таблица busvokzal.
            coords = HotelsDb.GetBusStationCoordinatesWithCity(stationId)
            If coords Is Nothing Then
                ErrorMessage = "Автовокзал с station_id=" & stationId & " не найден в базе данных."
                Return
            End If

            ResolvedStationId = stationId
            ResolvedStationName = coords.BusStationName
            ResolvedStationNameInstr = coords.PlaceNameInstrumental
            ResolvedStationCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "автовокзала"
        ElseIf hasVoenkomatId Then
            ' /{city2}/{city_id}/mil/hotels-near-voenkomat/{voenkomat_id} — та же схема, что у
            ' музея, источник координат и города — таблица voenkomats.
            coords = HotelsDb.GetVoenkomatCoordinatesWithCity(voenkomatId)
            If coords Is Nothing Then
                ErrorMessage = "Военкомат с voenkomat_id=" & voenkomatId & " не найден в базе данных."
                Return
            End If

            ResolvedVoenkomatId = voenkomatId
            ResolvedVoenkomatName = coords.VoenkomatName
            ResolvedVoenkomatNameInstr = coords.PlaceNameInstrumental
            ResolvedVoenkomatCategory = coords.PlaceCategoryName
            ' Адрес в сниппет не берём намеренно — ResolvedPlaceAddress остаётся пустым, и
            ' фраза "нужно найти место рядом с адресом: ..." на этой странице не появляется
            ' (PlaceAddressSentence требует и адрес, и родовое слово, хватает отсутствия
            ' одного). Родовое слово при этом оставлено: понадобится адрес — вернуть его
            ' обратно одной строкой.
            ResolvedPlaceKindGenitive = "военкомата"
        ElseIf hasComplexId Then
            ' /{city2}/{city_id}/residential-complex/hotels-near-residential-complex/{complex_id} —
            ' та же схема, что у музея, источник координат и города — таблица residential_complex.
            coords = HotelsDb.GetResidentialComplexCoordinatesWithCity(complexId)
            If coords Is Nothing Then
                ErrorMessage = "Жилой комплекс с complex_id=" & complexId & " не найден в базе данных."
                Return
            End If

            ResolvedComplexId = complexId
            ResolvedComplexName = coords.ResidentialComplexName
            ResolvedComplexNameInstr = coords.PlaceNameInstrumental
            ResolvedComplexCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "жилого комплекса"
        ElseIf hasBathhouseId Then
            ' /{city2}/{city_id}/bathhouses/hotels-near-bathhouse/{bathhouse_id} — та же схема,
            ' что у ЖК, источник координат и города — таблица bathhouse.
            coords = HotelsDb.GetBathhouseCoordinatesWithCity(bathhouseId)
            If coords Is Nothing Then
                ErrorMessage = "Баня с bathhouse_id=" & bathhouseId & " не найдена в базе данных."
                Return
            End If

            ResolvedBathhouseId = bathhouseId
            ResolvedBathhouseName = coords.BathhouseName
            ResolvedBathhouseNameInstr = coords.PlaceNameInstrumental
            ResolvedBathhouseCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "бани"
        ElseIf hasCourtId Then
            ' /{city2}/{city_id}/law-court/{law_court2}/{court_id} — источник координат и
            ' города таблица law_court. Слаг здесь настоящий, поэтому забираем и его.
            coords = HotelsDb.GetLawCourtCoordinatesWithCity(courtId)
            If coords Is Nothing Then
                ErrorMessage = "Суд с court_id=" & courtId & " не найден в базе данных."
                Return
            End If

            ResolvedCourtId = courtId
            ResolvedCourtName = coords.LawCourtName
            ResolvedCourtUrlSlug = coords.LawCourtUrlSlug
            ResolvedCourtNameInstr = coords.PlaceNameInstrumental
            ResolvedCourtCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "суда"
        ElseIf hasRestaurantId Then
            ' /{city2}/{city_id}/restaurants/hotels-near-restaurant/{restaurant_id} — та же
            ' схема, что у музея, источник координат и города — таблица restaurant.
            coords = HotelsDb.GetRestaurantCoordinatesWithCity(restaurantId)
            If coords Is Nothing Then
                ErrorMessage = "Ресторан с restaurant_id=" & restaurantId & " не найден в базе данных."
                Return
            End If

            ResolvedRestaurantId = restaurantId
            ResolvedRestaurantName = coords.RestaurantName
            ResolvedRestaurantNameInstr = coords.PlaceNameInstrumental
            ResolvedRestaurantCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress

            ' Родительный берём от КАТЕГОРИИ записи, а не от названия раздела: в таблице
            ' restaurant вперемешку рестораны, бары, кафе и столовые, и на странице бара
            ' сниппет писал "Для посещения ресторана" (заметил владелец). Тот же приём, что
            ' у аквапарков ниже. Категории нет или просклонять нечем — остаётся "ресторана":
            ' раздел всё-таки ресторанов, и это вернее, чем предложение без типа вовсе.
            ResolvedPlaceKindGenitive = PlaceKindGenitive(coords.PlaceCategoryName, "ресторана")
        ElseIf hasChurchId Then
            ' /{city2}/{city_id}/churches/hotels-near-church/{church_id} — та же схема, что у
            ' ресторана, источник координат и города — таблица churches.
            coords = HotelsDb.GetChurchCoordinatesWithCity(churchId)
            If coords Is Nothing Then
                ErrorMessage = "Церковь с church_id=" & churchId & " не найдена в базе данных."
                Return
            End If

            ResolvedChurchId = churchId
            ResolvedChurchName = coords.ChurchName
            ResolvedChurchNameInstr = coords.PlaceNameInstrumental
            ResolvedChurchCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ' Родовое слово одно на весь справочник, хотя в названиях встречаются и храмы, и
            ' соборы: тип записи в таблице не хранится, а каталог называется "Церкви".
            ResolvedPlaceKindGenitive = "церкви"
        ElseIf hasZagsId Then
            ' /{city2}/{city_id}/zags/hotels-near-zags/{zags_id} — та же схема, что у церкви,
            ' источник координат и города — таблица zags.
            coords = HotelsDb.GetZagsCoordinatesWithCity(zagsId)
            If coords Is Nothing Then
                ErrorMessage = "ЗАГС с zags_id=" & zagsId & " не найден в базе данных."
                Return
            End If

            ResolvedZagsId = zagsId
            ResolvedZagsName = coords.ZagsName
            ResolvedZagsNameInstr = coords.PlaceNameInstrumental
            ResolvedZagsCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "ЗАГСа"
        ElseIf hasExpoId Then
            ' /{city2}/{city_id}/expo/{expocenter_translit}/{expo_id} — та же схема, что у
            ' пляжа: источник координат и города таблица expocenter, слаг настоящий
            ' (колонка expocenter_translit), поэтому забираем и его.
            coords = HotelsDb.GetExpoCoordinatesWithCity(expoId)
            If coords Is Nothing Then
                ErrorMessage = "Экспоцентр с expo_id=" & expoId & " не найден в базе данных."
                Return
            End If

            ResolvedExpoId = expoId
            ResolvedExpoName = coords.ExpoName
            ResolvedExpoUrlSlug = coords.ExpoUrlSlug
            ResolvedExpoNameInstr = coords.PlaceNameInstrumental
            ResolvedExpoCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "экспоцентра"
        ElseIf hasAquaParkId Then
            ' /{city2}/{city_id}/aqua-parks/hotels-near-aqua-park/{aquapark_id} — та же схема,
            ' что у зоопарка: источник координат и города таблица aquapark, слаг в адресе один
            ' на все записи.
            coords = HotelsDb.GetAquaParkCoordinatesWithCity(aquaParkId)
            If coords Is Nothing Then
                ErrorMessage = "Аквапарк с aquapark_id=" & aquaParkId & " не найден в базе данных."
                Return
            End If

            ResolvedAquaParkId = aquaParkId
            ResolvedAquaParkName = coords.AquaParkName
            ResolvedAquaParkNameInstr = coords.PlaceNameInstrumental
            ResolvedAquaParkCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress

            ' Родительный падеж берём от КАТЕГОРИИ записи, а не от названия раздела. Строка
            ' "аквапарка" стояла здесь одна на весь раздел, а в таблице aquapark лежат ещё
            ' бассейны, бани, спа-салоны, пляжи, сауны, стадионы и катки (см. json_ и
            ' CategoryGenitiveForms) — на странице бани сниппет писал "Для посещения
            ' аквапарка".
            '
            ' Категории нет или её нет в таблице падежей — остаётся прежнее "аквапарка":
            ' раздел всё-таки аквапарков, и это вернее, чем предложение без типа вовсе.
            ResolvedPlaceKindGenitive = CategoryGenitive(coords.PlaceCategoryName)

            If String.IsNullOrEmpty(ResolvedPlaceKindGenitive) Then
                ResolvedPlaceKindGenitive = "аквапарка"
            End If
        ElseIf hasFsinId Then
            ' /{city2}/{city_id}/fsin/hotels-near-fku/{fsin_id} — та же схема, что у зоопарка:
            ' источник координат и города таблица fsin, слаг в адресе один на все записи.
            coords = HotelsDb.GetFsinCoordinatesWithCity(fsinId)
            If coords Is Nothing Then
                ErrorMessage = "Учреждение ФСИН с fsin_id=" & fsinId & " не найдено в базе данных."
                Return
            End If

            ResolvedFsinId = fsinId
            ResolvedFsinName = coords.FsinName
            ResolvedFsinNameInstr = coords.PlaceNameInstrumental
            ResolvedFsinCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "учреждения ФСИН"
        ElseIf hasFactoryId Then
            ' /{city2}/{city_id}/factories/hotels-near-factory/{factory_id} — та же схема, что у зоопарка:
            ' источник координат и города таблица factories, слаг в адресе один на все записи.
            coords = HotelsDb.GetFactoryCoordinatesWithCity(factoryId)
            If coords Is Nothing Then
                ErrorMessage = "Завод с factory_id=" & factoryId & " не найден в базе данных."
                Return
            End If

            ResolvedFactoryId = factoryId
            ResolvedFactoryName = coords.FactoryName
            ResolvedFactoryNameInstr = coords.PlaceNameInstrumental
            ResolvedFactoryCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress

            ' Родительный от КАТЕГОРИИ записи, а не от названия раздела — как у ресторанов
            ' выше и у аквапарков ниже: в таблице factories лежат и фабрики, и комбинаты, и
            ' типографии, а сниппет у всех писал "Для посещения завода". Категории нет или
            ' просклонять нечем — остаётся "завода", раздел всё-таки заводов.
            ResolvedPlaceKindGenitive = PlaceKindGenitive(coords.PlaceCategoryName, "завода")
        ElseIf hasMfcId Then
            ' /{city2}/{city_id}/mfc/hotels-near-mfc/{mfc_id} — та же схема, что у зоопарка:
            ' источник координат и города таблица mfc, слаг в адресе один на все записи.
            coords = HotelsDb.GetMfcCoordinatesWithCity(mfcId)
            If coords Is Nothing Then
                ErrorMessage = "МФЦ с mfc_id=" & mfcId & " не найден в базе данных."
                Return
            End If

            ResolvedMfcId = mfcId
            ResolvedMfcName = coords.MfcName
            ResolvedMfcNameInstr = coords.PlaceNameInstrumental
            ResolvedMfcCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "МФЦ"
        ElseIf hasMosqueId Then
            ' /{city2}/{city_id}/mosques/hotels-near-mosque/{mosque_id} — та же схема, что у зоопарка:
            ' источник координат и города таблица mosque, слаг в адресе один на все записи.
            coords = HotelsDb.GetMosqueCoordinatesWithCity(mosqueId)
            If coords Is Nothing Then
                ErrorMessage = "Мечеть с mosque_id=" & mosqueId & " не найдена в базе данных."
                Return
            End If

            ResolvedMosqueId = mosqueId
            ResolvedMosqueName = coords.MosqueName
            ResolvedMosqueNameInstr = coords.PlaceNameInstrumental
            ResolvedMosqueCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "мечети"
        ElseIf hasParkId Then
            ' /{city2}/{city_id}/parks/hotels-near-park/{park_id} — та же схема, что у зоопарка:
            ' источник координат и города таблица parks, слаг в адресе один на все записи.
            coords = HotelsDb.GetParkCoordinatesWithCity(parkId)
            If coords Is Nothing Then
                ErrorMessage = "Парк с park_id=" & parkId & " не найден в базе данных."
                Return
            End If

            ResolvedParkId = parkId
            ResolvedParkName = coords.ParkName
            ResolvedParkNameInstr = coords.PlaceNameInstrumental
            ResolvedParkCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "парка"
        ElseIf hasZooId Then
            ' /{city2}/{city_id}/zoo/hotels-near-zoo/{zoo_id} — та же схема, что у театра:
            ' источник координат и города таблица zoo, слаг в адресе один на все записи.
            coords = HotelsDb.GetZooCoordinatesWithCity(zooId)
            If coords Is Nothing Then
                ErrorMessage = "Зоопарк с zoo_id=" & zooId & " не найден в базе данных."
                Return
            End If

            ResolvedZooId = zooId
            ResolvedZooName = coords.ZooName
            ResolvedZooNameInstr = coords.PlaceNameInstrumental
            ResolvedZooCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "зоопарка"
        ElseIf hasEmbassyId Then
            ' /{city2}/{city_id}/embassy/{embassy2}/{embassy_id} — та же схема, что у ночного
            ' клуба: источник координат и города таблица embassy, слаг настоящий (колонка
            ' embassy2), поэтому забираем и его.
            coords = HotelsDb.GetEmbassyCoordinatesWithCity(embassyId)
            If coords Is Nothing Then
                ErrorMessage = "Посольство с embassy_id=" & embassyId & " не найдено в базе данных."
                Return
            End If

            ResolvedEmbassyId = embassyId
            ResolvedEmbassyName = coords.EmbassyName
            ResolvedEmbassyUrlSlug = coords.EmbassyUrlSlug
            ResolvedEmbassyNameInstr = coords.PlaceNameInstrumental
            ResolvedEmbassyCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "посольства"
        ElseIf hasNightClubId Then
            ' /{city2}/{city_id}/night-clubs/{nightclub2}/{nightclub_id} — та же схема, что у
            ' стадиона: источник координат и города таблица nightclubs, слаг настоящий
            ' (колонка nightclub2), поэтому забираем и его.
            coords = HotelsDb.GetNightClubCoordinatesWithCity(nightClubId)
            If coords Is Nothing Then
                ErrorMessage = "Ночной клуб с nightclub_id=" & nightClubId & " не найден в базе данных."
                Return
            End If

            ResolvedNightClubId = nightClubId
            ResolvedNightClubName = coords.NightClubName
            ResolvedNightClubUrlSlug = coords.NightClubUrlSlug
            ResolvedNightClubNameInstr = coords.PlaceNameInstrumental
            ResolvedNightClubCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "клуба"
        ElseIf hasTheaterId Then
            ' /{city2}/{city_id}/theaters/hotels-near-theater/{theater_id} — та же схема, что
            ' у ЗАГСа: источник координат и города таблица theaters, слаг в адресе один на все
            ' записи.
            coords = HotelsDb.GetTheaterCoordinatesWithCity(theaterId)
            If coords Is Nothing Then
                ErrorMessage = "Театр с theater_id=" & theaterId & " не найден в базе данных."
                Return
            End If

            ResolvedTheaterId = theaterId
            ResolvedTheaterName = coords.TheaterName
            ResolvedTheaterNameInstr = coords.PlaceNameInstrumental
            ResolvedTheaterCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "театра"
        ElseIf hasStadiumId Then
            ' /{city2}/{city_id}/stadiums/{stadium2}/{stadium_id} — та же схема, что у
            ' экспоцентра: источник координат и города таблица stadiums, слаг настоящий
            ' (колонка stadium2), поэтому забираем и его.
            coords = HotelsDb.GetStadiumCoordinatesWithCity(stadiumId)
            If coords Is Nothing Then
                ErrorMessage = "Стадион с stadium_id=" & stadiumId & " не найден в базе данных."
                Return
            End If

            ResolvedStadiumId = stadiumId
            ResolvedStadiumName = coords.StadiumName
            ResolvedStadiumUrlSlug = coords.StadiumUrlSlug
            ResolvedStadiumNameInstr = coords.PlaceNameInstrumental
            ResolvedStadiumCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "стадиона"
        ElseIf hasVetkaId Then
            ' /{city2}/{city_id}/vetki/{vetka2}/{vetka_id} — источник названия и слага таблица
            ' vetka, а точка поиска — центр города (см. GetVetkaCoordinatesWithCity).
            coords = HotelsDb.GetVetkaCoordinatesWithCity(vetkaId)
            If coords Is Nothing Then
                ErrorMessage = "Ветка метро с vetka_id=" & vetkaId & " не найдена в базе данных."
                Return
            End If

            ResolvedVetkaId = vetkaId
            ResolvedVetkaName = coords.VetkaName
            ResolvedVetkaUrlSlug = coords.VetkaUrlSlug
            ResolvedVetkaNamePred = coords.PlaceNameInstrumental
            ' Ни адреса, ни категории у ветки метро нет: адрес есть у станции, а не у линии.
            ' Поэтому фраза "нужно найти место рядом с адресом" на этой странице не появится —
            ' ResolvedPlaceAddress остаётся пустым, см. PlaceAddressSentence.
        ElseIf hasBeachId Then
            ' /{city2}/{city_id}/beaches/{beach2}/{beach_id} — источник координат и города
            ' таблица beaches. Слаг здесь настоящий (колонка beach2), поэтому забираем и его,
            ' как у судов.
            coords = HotelsDb.GetBeachCoordinatesWithCity(beachId)
            If coords Is Nothing Then
                ErrorMessage = "Пляж с beach_id=" & beachId & " не найден в базе данных."
                Return
            End If

            ResolvedBeachId = beachId
            ResolvedBeachName = coords.BeachName
            ResolvedBeachUrlSlug = coords.BeachUrlSlug
            ResolvedBeachNameInstr = coords.PlaceNameInstrumental
            ResolvedBeachCategory = coords.PlaceCategoryName
            ResolvedPlaceAddress = coords.PlaceAddress
            ResolvedPlaceKindGenitive = "пляжа"
        ElseIf hasAreaId Then
            ' /{city2}/{city_id}/area/{area2}/{area_id} — источник координат и города таблица
            ' area. Слаг настоящий (колонка area2), поэтому забираем и его.
            '
            ' ResolvedPlaceAddress/ResolvedPlaceKindGenitive здесь намеренно не заполняются:
            ' своего адреса у района нет, и фраза "нужно найти место рядом с адресом" была бы
            ' про дом, а не про район (см. GetDistrictCoordinatesWithCity).
            coords = HotelsDb.GetDistrictCoordinatesWithCity(areaId)
            If coords Is Nothing Then
                ErrorMessage = "Район с area_id=" & areaId & " не найден в базе данных."
                Return
            End If

            ResolvedDistrictId = areaId
            ResolvedDistrictName = coords.DistrictName
            ResolvedDistrictUrlSlug = coords.DistrictUrlSlug
        Else
            ' Без street_id — лендинг на весь город (Rewrites_city: /{city2}/{city_id} →
            ' Landing.aspx?city2=...&s_city={city_id}), координаты — центр города
            ' (city.lat_city/city.lng_city), а не конкретная улица.
            Dim cityIdRaw As String = Q("s_city")
            Dim cityId As Integer
            If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) Then
                ErrorMessage = "Не указан street_id или s_city. Откройте страницу как Landing.aspx?street_id=123 " &
                    "(лендинг по улице) или Landing.aspx?s_city=1 (лендинг по городу)."
                Return
            End If

            coords = HotelsDb.GetCityCenter(cityId)
            If coords Is Nothing Then
                Response.RedirectPermanent("/", True)
                Return
            End If
        End If

        ResolvedCityName = coords.CityName
        ResolvedCityNamePred = coords.CityNamePrepositional
        ResolvedCityTypePred = coords.CityTypePrepositional
        ResolvedCityUrl = coords.CityUrlSlug
        ResolvedCityId = coords.CityId
        ResolvedCountryId = coords.CountryId
        ResolvedCountryName = coords.CountryName
        ResolvedCountryUrl = coords.CountryUrlSlug
        ResolvedPartId = coords.PartId
        ResolvedPartName = coords.PartName

        ' 01.01.2027: городской лендинг с count_hotels=0 есть только у России. Для стран
        ' Островка наоборот: в каталоге остаётся только областной центр (parts.obl_center),
        ' а ВСЕ ОСТАЛЬНЫЕ города — 301 на область города (city.part → parts.id), если
        ' области нет — на страну, если нет и страны — в общий каталог. Островок не
        ' смотрит на count_hotels: он считается по bigdata, а не по партнёрскому фиду.
        ' Только для обычного города: у улицы/метро/вокзала своя точка и своя выдача.
        If IsPlainCityLanding() Then
            Dim shouldRedirect As Boolean = False
            If IsRussianCity() Then
                Dim cityCountHotels As Integer? = HotelsDb.GetCityCountHotels(ResolvedCityId, includeHidden:=True)
                shouldRedirect = cityCountHotels.HasValue AndAlso cityCountHotels.Value = 0
            ElseIf HotelsDb.UsesOstrovokFeed(ResolvedCountryId) Then
                Dim isRegionalCenter As Boolean = coords.PartOblCenterCityId > 0 AndAlso
                    coords.PartOblCenterCityId = ResolvedCityId
                shouldRedirect = Not isRegionalCenter
            End If
            If shouldRedirect Then
                Dim target As String = "/catalog"
                If ResolvedCountryId > 0 Then
                    Dim countryPath As String = "/catalog/" & HotelsFormat.UrlSlug(ResolvedCountryUrl) & "/" &
                        ResolvedCountryId.ToString(CultureInfo.InvariantCulture)
                    target = countryPath
                    If ResolvedPartId > 0 AndAlso Not String.IsNullOrWhiteSpace(ResolvedPartName) Then
                        target = countryPath & "/part/" &
                            HttpUtility.UrlPathEncode(HotelsFormat.Slugify(ResolvedPartName)) & "/" &
                            ResolvedPartId.ToString(CultureInfo.InvariantCulture)
                    End If
                End If
                Response.RedirectPermanent(target, True)
                Return
            End If
        End If

        ' Улица без предложного падежа (street.street_pred пуст в БД) — 301 на город.
        '
        ' Предложный падеж — это весь заголовок такой страницы: "Гостиницы на улице
        ' Намёткина". Без него остаётся именительный, и H1 с title получаются косноязычными
        ' ("Гостиницы улица Намёткина"), а сниппет под заголовком — тем более. Держать такую
        ' страницу в поиске незачем: город её полностью заменяет и по смыслу, и по выдаче —
        ' отели там те же, просто радиусом пошире.
        '
        ' Именно 301, а не noindex: страница не пустая (отели на ней есть), она просто не
        ' должна существовать отдельно, и вес с неё пусть уходит городу.
        '
        ' Туда же — улица без координат. Широта с долготой в справочнике строковые, и у
        ' части улиц там пусто или лежит не число (из-за этого страница и падала в
        ' FormatException, пока чтение координат не стало терпимым — см.
        ' HotelsDb.ReadCoordinate). Нулевые координаты — это точка в Гвинейском заливе:
        ' поиск вокруг неё не найдёт ничего, и вместо выдачи человек увидит пустую
        ' страницу. Город на её месте полезнее.
        '
        ' Проверка стоит до тяжёлой части Page_Load — до справочников города, метро, районов
        ' и пляжей и до самого поиска: уходим сразу, ничего из этого не понадобится.
        If hasStreetId AndAlso ResolvedCityId > 0 AndAlso
           (String.IsNullOrEmpty(ResolvedStreetNamePred) OrElse
            (coords.Latitude = 0 AndAlso coords.Longitude = 0)) Then
            Response.RedirectPermanent("/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId, True)
            Return
        End If

        ResolvedPartAreaName = HotelsDb.GetPartAreaNameForCity(ResolvedCityId)

        ' Спрашиваем только для страницы самого города: у улицы, вокзала и станции метро
        ' свои заголовок и описание, городские им не подходят (см. GetPageTitle,
        ' GetPageDescription).
        If IsPlainCityLanding() Then
            ' Из справочника нужен только description: заголовок страницы города больше не
            ' берётся из city.title, он собирается в GetPageTitle (см. комментарий там).
            Dim cityMeta As HotelsDb.CityPageMeta = HotelsDb.GetCityPageMeta(ResolvedCityId)
            CityPageDescription = cityMeta.Description
        End If

        ' Для лендинга города это тот же объект, что и coords (из кэша), для лендинга улицы —
        ' центр её города.
        Dim cityCenter As GeoPoint = HotelsDb.GetCityCenter(ResolvedCityId)
        If cityCenter IsNot Nothing Then
            CityCenterLat = cityCenter.Latitude
            CityCenterLng = cityCenter.Longitude
            HasCityCenter = (CityCenterLat <> 0 OrElse CityCenterLng <> 0)
            ResolvedCityNameGenitive = cityCenter.CityNameGenitive
            ResolvedPartOblCenterCityId = cityCenter.PartOblCenterCityId
        End If

        AvailableMetroStations = HotelsDb.GetMetroStationsForCity(ResolvedCityId)
        AvailableDistricts = HotelsDb.GetDistrictsForCity(ResolvedCityId)
        AvailableBeaches = HotelsDb.GetBeachesForCity(ResolvedCityId)
        CityCatalogLinks = HotelsDb.GetAvailableCatalogsForCity(ResolvedCityId, ResolvedCityUrl)

        ' Точка поиска по умолчанию — центр города/улицы (coords, из БД). Выбор станции метро,
        ' района или пляжа в фильтре её переопределяет — тот же приём, что street_id
        ' переопределяет центр города координатами улицы. Метро/район/пляж — взаимоисключающие
        ' вкладки одной модалки (#locationModal, см. Landing.aspx/landing.js — выбор одной там же
        ' сбрасывает остальные), но URL не запрещает задать несколько параметров сразу — в этом
        ' случае побеждает пляж (проверяется последним). coords переиспользуется из
        ' HttpRuntime.Cache (см. GetCityCenter/GetStreetCoordinatesWithCity) — саму coords
        ' мутировать нельзя, испортили бы кэш для всех остальных посетителей этой страницы,
        ' поэтому переопределяем через отдельные effectiveLat/effectiveLng, а не через
        ' coords.Latitude/Longitude напрямую. Значения фильтров "metro"/"district"/"beach" в
        ' URL — числовой id, а не название: устойчивее к совпадающим/похожим названиям (см.
        ' HotelsDb.GetMetroStationsForCity/GetDistrictsForCity/GetBeachesForCity). Резолвим один
        ' раз здесь — SelectedMetroStation/SelectedDistrict/SelectedBeach переиспользуются ниже
        ' и для лейблов кнопок-открывашек (SelectedMetroLabel/SelectedDistrictLabel/
        ' SelectedBeachLabel).
        Dim effectiveLat As Double = coords.Latitude
        Dim effectiveLng As Double = coords.Longitude
        Dim selectedMetroId As Integer
        If Integer.TryParse(Q("metro"), selectedMetroId) Then
            SelectedMetroStation = AvailableMetroStations.FirstOrDefault(Function(m) m.StationId = selectedMetroId)
            ' Координаты проверяем: со станциями без ветки (см. GetMetroStationsForCity)
            ' сюда доходят и строки без координат, а нулевые увели бы поиск в Атлантику.
            If SelectedMetroStation IsNot Nothing AndAlso
               (SelectedMetroStation.Latitude <> 0 OrElse SelectedMetroStation.Longitude <> 0) Then
                effectiveLat = SelectedMetroStation.Latitude
                effectiveLng = SelectedMetroStation.Longitude
            End If
        End If
        Dim selectedDistrictId As Integer
        If Integer.TryParse(Q("district"), selectedDistrictId) Then
            SelectedDistrict = AvailableDistricts.FirstOrDefault(Function(d) d.AreaId = selectedDistrictId)
            If SelectedDistrict IsNot Nothing Then
                effectiveLat = SelectedDistrict.Latitude
                effectiveLng = SelectedDistrict.Longitude
            End If
        End If
        Dim selectedBeachId As Integer
        If Integer.TryParse(Q("beach"), selectedBeachId) Then
            SelectedBeach = AvailableBeaches.FirstOrDefault(Function(b) b.BeachId = selectedBeachId)
            If SelectedBeach IsNot Nothing Then
                effectiveLat = SelectedBeach.Latitude
                effectiveLng = SelectedBeach.Longitude
            End If
        End If
        ' geo_id резолвится (живой HTTP-вызов к Яндексу) только когда он реально нужен СРАЗУ —
        ' для живого поиска по звёздам/цене (см. ShouldUseLiveYandexSearch ниже, тот же признак
        ' hasStarsOrPrice). Раньше резолвился безусловно на КАЖДЫЙ заход на лендинг — исключительно
        ' ради дозагрузки на полноэкранной карте (MapTempJson), которую открывает не каждый
        ' посетитель; это блокировало рендер обычной страницы этим внешним вызовом без всякой
        ' нужды. Для карты вместо geo_id теперь передаётся название города — MapMove.ashx резолвит
        ' geo_id сам, по запросу, только когда карту реально подвинули (см. тот же приём там).
        ' geo_id нужен для живого поиска на всех лендингах (решение владельца 16.12.2026:
        ' список везде берётся из hotels/search, как на /vladikavkaz/65). Резолв кэшируется
        ' на час по городу, так что обычный рендер внешним вызовом не блокируется.
        LandingGeoId = ResolveLandingGeoId(ResolvedCityName)
        ' Вокзал/аэропорт/метро — та же логика "конкретная точка", что и street_id (не центр города).
        Dim isSpecificPoint As Boolean = hasVokId OrElse hasStreetId OrElse hasMetroId OrElse hasScienceId OrElse
            hasMuseumId OrElse hasHospitalId OrElse hasMallId OrElse hasHallId OrElse
            hasAgencyId OrElse hasEduId OrElse hasStationId OrElse hasVoenkomatId OrElse
            hasComplexId OrElse hasBathhouseId OrElse hasCourtId OrElse hasRestaurantId OrElse
            hasChurchId OrElse hasZagsId OrElse hasVetkaId OrElse hasBeachId OrElse hasAreaId OrElse
            hasExpoId OrElse hasStadiumId OrElse hasTheaterId OrElse hasNightClubId OrElse
            hasEmbassyId OrElse hasZooId OrElse hasAquaParkId OrElse
            hasFsinId OrElse hasFactoryId OrElse hasMfcId OrElse hasMosqueId OrElse hasParkId
        LandingIsPoint = isSpecificPoint

        SearchFormControl.DefaultCityName = ResolvedCityName
        SearchFormControl.DefaultAdultsCount = StayAdults.ToString(CultureInfo.InvariantCulture)
        SearchFormControl.DefaultLocationName = If(hasVokId, ResolvedVokName,
            If(hasStreetId, ResolvedStreetName,
            If(hasMetroId, ResolvedMetroName,
            If(hasScienceId, ResolvedScienceName,
            If(hasMuseumId, ResolvedMuseumName,
            If(hasHospitalId, ResolvedHospitalName,
            If(hasMallId, ResolvedMallName,
            If(hasHallId, ResolvedHallName,
            If(hasAgencyId, ResolvedAgencyName,
            If(hasEduId, ResolvedEduName,
            If(hasStationId, ResolvedStationName,
            If(hasVoenkomatId, ResolvedVoenkomatName,
            If(hasComplexId, ResolvedComplexName,
            If(hasBathhouseId, ResolvedBathhouseName,
            If(hasCourtId, ResolvedCourtName,
            If(hasRestaurantId, ResolvedRestaurantName,
            If(hasChurchId, ResolvedChurchName,
            If(hasZagsId, ResolvedZagsName,
            If(hasExpoId, ResolvedExpoName,
            If(hasStadiumId, ResolvedStadiumName,
            If(hasTheaterId, ResolvedTheaterName,
            If(hasNightClubId, ResolvedNightClubName,
            If(hasEmbassyId, ResolvedEmbassyName,
            If(hasZooId, ResolvedZooName,
            If(hasFsinId, ResolvedFsinName,
            If(hasFactoryId, ResolvedFactoryName,
            If(hasMfcId, ResolvedMfcName,
            If(hasMosqueId, ResolvedMosqueName,
            If(hasParkId, ResolvedParkName,
            If(hasAquaParkId, ResolvedAquaParkName,
            If(hasVetkaId, ResolvedVetkaName,
            If(hasBeachId, ResolvedBeachName,
            If(hasAreaId, ResolvedDistrictName, ResolvedCityName)))))))))))))))))))))))))))))))))
        ' Лендинг на весь город (без конкретной улицы/вокзала/метро) — точка поиска здесь буквально
        ' центр города (city.lat_city/lng_city, см. GetCityCenter), поэтому и место в форме
        ' называем так же, а не просто дублируем название города вторым полем.
        If Not isSpecificPoint Then
            SearchFormControl.DefaultDestinationText = "центр " & ResolvedCityName
        End If
        ' Без этого lat/lng в форме поиска оставались бы пустыми: у Landing.aspx в адресе
        ' нет lat/lng (там city2/s_city) — только резолвленные из БД координаты (coords) знают
        ' точку, а форма отправляется на отдельную страницу (/online), где своих lat/lng ещё нет.
        SearchFormControl.DefaultLat = effectiveLat.ToString(CultureInfo.InvariantCulture)
        SearchFormControl.DefaultLng = effectiveLng.ToString(CultureInfo.InvariantCulture)

        ' Выбранное на этой странице место (метро/район/пляж) уезжает вместе с формой поиска:
        ' искали гостиницы у метро на городской странице — в выдаче /online хотим видеть их же,
        ' а не весь город (тот же id фильтра там резолвится по справочнику города, найденного
        ' по координатам поиска, см. ApplySelectedLocationFromQuery в Search_yandex.aspx.vb).
        ' Передаём только резолвленный выбор (Selected*), а не сырой Q("metro"): id, которого
        ' нет в справочнике города, на выдаче всё равно не найдётся, и незачем тащить его в
        ' адрес. Координаты точки уже переданы выше через effectiveLat/effectiveLng — фильтр
        ' нужен, чтобы выдача осталась подписана этим местом (чип, расстояния до него).
        ' Если человек сменит город в поле "Куда поедете?", скрипт формы эти поля обнулит
        ' (см. yaClearSearchCoords в search-form.js) — вместе с координатами.
        Dim hasLocationFilter As Boolean = SelectedMetroStation IsNot Nothing OrElse
            SelectedDistrict IsNot Nothing OrElse SelectedBeach IsNot Nothing
        ' Вместе с выбором едет и город, к чьему справочнику относится его id. Без этого
        ' выдача определяет город сама — по координатам точки поиска, — и у станции на краю
        ' агломерации это оказывается другой город: метро Аникеевка московское, а стоит в
        ' Красногорске, и вся страница выдачи уезжала в Красногорск, а фильтр метро молча
        ' терялся (московский id в красногорском справочнике не находится).
        If hasLocationFilter AndAlso ResolvedCityId > 0 Then
            SearchFormControl.CarriedLocationFields.Add(New KeyValuePair(Of String, String)(
                "city_id", ResolvedCityId.ToString(CultureInfo.InvariantCulture)))
        End If

        ' Лендинг самой станции — /{city2}/{city_id}/metro/{slug}/{metro_id} — это тот же
        ' контекст "ищем у этой станции", только заданный адресом страницы, а не фильтром
        ' сайдбара. В выдаче он выражается тем же параметром metro, поэтому и передаём его
        ' так же: иначе переход в поиск со страницы станции терял её совсем — оставались одни
        ' координаты, а по ним выдача называет город, в котором станция физически стоит
        ' (у Аникеевки это Красногорск, хотя приписана она к Москве).
        If Not hasLocationFilter AndAlso ResolvedMetroId > 0 AndAlso ResolvedCityId > 0 Then
            SearchFormControl.CarriedLocationFields.Add(New KeyValuePair(Of String, String)(
                "metro", ResolvedMetroId.ToString(CultureInfo.InvariantCulture)))
            SearchFormControl.CarriedLocationFields.Add(New KeyValuePair(Of String, String)(
                "city_id", ResolvedCityId.ToString(CultureInfo.InvariantCulture)))
        End If

        If SelectedMetroStation IsNot Nothing Then
            SearchFormControl.CarriedLocationFields.Add(New KeyValuePair(Of String, String)(
                "metro", SelectedMetroStation.StationId.ToString(CultureInfo.InvariantCulture)))
            SearchFormControl.DefaultDestinationText = ResolvedCityName & ", метро " & SelectedMetroStation.StationName
        End If
        If SelectedDistrict IsNot Nothing Then
            SearchFormControl.CarriedLocationFields.Add(New KeyValuePair(Of String, String)(
                "district", SelectedDistrict.AreaId.ToString(CultureInfo.InvariantCulture)))
                SearchFormControl.DefaultDestinationText = ResolvedCityName & ", " & DistrictNominativeText(SelectedDistrict.AreaName)
        End If
        If SelectedBeach IsNot Nothing Then
            SearchFormControl.CarriedLocationFields.Add(New KeyValuePair(Of String, String)(
                "beach", SelectedBeach.BeachId.ToString(CultureInfo.InvariantCulture)))
            SearchFormControl.DefaultDestinationText = ResolvedCityName & ", пляж " & SelectedBeach.BeachName
        End If

        ' Остальные фильтры сайдбара тоже уезжают в поиск: человек уже сказал, что ему нужно,
        ' и повторять выбор на странице выдачи не должен. Часть фильтров живёт в двух разных
        ' словарях — здесь свой (bigdata.dbo.Hotels), в выдаче свой (API Яндекс Путешествий),
        ' поэтому значения сопоставляются, а не копируются как есть. Каждое значение — отдельным
        ' скрытым полем: и звёзды, и тип, и удобства выбираются чекбоксами, то есть параметр в
        ' адресе повторяется (читается через QueryString.GetValues, а не как строка с запятыми).
        For Each starValue As String In ReadSelectedStars()
            SearchFormControl.CarriedFields.Add(New KeyValuePair(Of String, String)("stars", starValue))
        Next

        ' Тип размещения: здесь это русское название из процедуры поиска, в выдаче — ключ
        ' accomm_type Яндекса (см. HotelsDb.YandexAccommTypeKeysFor). Не сопоставившееся значение
        ' не наследуем: имя параметра у страниц общее ("ytype"), и чужое значение отфильтровало
        ' бы выдачу в ноль вместо того, чтобы просто не примениться.
        Dim carriedTypeKeys As New List(Of String)()
        For Each typeValue As String In ReadSelectedTypes()
            For Each typeKey As String In HotelsDb.YandexAccommTypeKeysFor(typeValue)
                If Not carriedTypeKeys.Contains(typeKey) Then
                    carriedTypeKeys.Add(typeKey)
                End If
            Next
        Next
        For Each typeKey As String In carriedTypeKeys
            SearchFormControl.CarriedFields.Add(New KeyValuePair(Of String, String)("ytype", typeKey))
        Next

        ' Удобства: в выдаче это булевы фильтры Яндекса — другое имя параметра (yflags) и другие
        ' ключи, см. HotelsDb.AmenityToYandexFlag. Удобства без пары у Яндекса не наследуются:
        ' фильтра для них там нет.
        Dim carriedFlagKeys As New List(Of String)()
        For Each amenityKey As String In ReadSelectedAmenities()
            Dim flagKey As String = Nothing
            If HotelsDb.AmenityToYandexFlag.TryGetValue(amenityKey, flagKey) AndAlso
               Not carriedFlagKeys.Contains(flagKey) Then
                carriedFlagKeys.Add(flagKey)
            End If
        Next
        For Each flagKey As String In carriedFlagKeys
            SearchFormControl.CarriedFields.Add(New KeyValuePair(Of String, String)("yflags", flagKey))
        Next

        ' "Рядом центр города" в выдаче — не флаг Яндекса, а свой постфильтр по расстоянию до
        ' точки поиска, у него отдельный параметр center=1 (см. IsCenterCheckedBool и
        ' CityCenterRadiusKm в Search_yandex.aspx.vb).
        If ReadSelectedAmenities().Any(Function(a) String.Equals(a, "hotel_city_center_nearby", StringComparison.OrdinalIgnoreCase)) Then
            SearchFormControl.CarriedFields.Add(New KeyValuePair(Of String, String)("center", "1"))
        End If

        ' Цена — одно имя параметра и один смысл на обеих страницах (рубли за ночь).
        For Each priceParam As String In New String() {"pricemin", "pricemax"}
            If Not String.IsNullOrEmpty(Q(priceParam)) Then
                SearchFormControl.CarriedFields.Add(New KeyValuePair(Of String, String)(priceParam, Q(priceParam)))
            End If
        Next

        ' Сортировка. В выдаче их две — локальная (sort) и яндексовская (ysort); передаём в обе,
        ' видна будет та, чей список там сейчас активен. Наследуем только варианты, которые есть
        ' и там: "дальше" (distance_desc) выдача не знает и молча показала бы "ближе", а "ближе"
        ' и так её значение по умолчанию.
        Dim landingSortKey As String = CurrentSortKey()
        If landingSortKey = "price_asc" OrElse landingSortKey = "price_desc" Then
            SearchFormControl.CarriedFields.Add(New KeyValuePair(Of String, String)("sort", landingSortKey))
            SearchFormControl.CarriedFields.Add(New KeyValuePair(Of String, String)("ysort", landingSortKey))
        End If

        ' На лендинге целого города (без конкретной улицы/вокзала/метро) отелей рядом с самим
        ' центром города может быть мало — радиус 50 км (решение владельца 16.12.2026, см.
        ' /vladikavkaz/65). На лендинге конкретной точки он должен быть точечным: вокруг
        ' станции метро человек ищет гостиницу рядом, а не в другом конце города —
        ' иначе на /moskva/1/metro/beskudnikovo/986 в выдаче были отели за 13–50 км.
        ' 31.12.2026: для метро и ТЦ базовый максимум — 3 км, а если там меньше 15
        ' объектов — 5 км (см. повторный BindResults ниже). Остальные точки — 10 км.
        Dim usesSmallBaseRadius As Boolean = hasMetroId OrElse hasMallId OrElse hasScienceId OrElse (hasVokId AndAlso ResolvedVokType = 1) OrElse IsGenericPlaceLanding()
        Dim defaultRadius As Double = If(usesSmallBaseRadius, 3, If(isSpecificPoint, 10, 50))
        ' Для формы поиска выбранное метро/район/пляж — такая же конкретная точка, как улица
        ' или вокзал: городской радиус вокруг станции метро увёл бы выдачу /online в соседние
        ' районы, и от переданного фильтра остался бы один чип. Радиус самой этой страницы не
        ' трогаем — её выдача считается ниже от того же defaultRadius, что и до правки.
        Dim formRadius As Double = If(isSpecificPoint OrElse hasLocationFilter, 10, defaultRadius)
        SearchFormControl.DefaultRadius = formRadius.ToString(CultureInfo.InvariantCulture)

        ' Канонический URL: city2 в адресе должен совпадать с city.city2 для city_id этого
        ' города/улицы/вокзала/научного центра, frend_url (общее имя параметра у всех этих
        ' режимов, см. web.config) — со street.street_url, vok.vok2 либо фиксированной
        ' строкой ScienceUrlSlug (у science своей колонки-слага нет), а s_city —
        ' с самим city_id (select city_id from city where city_id = <s_city из URL>, т.е.
        ' просто сверка числа). Если что-то не совпадает — 301 на корректный адрес (защита
        ' от дублей контента).
        Dim urlCity2 As String = Q("city2")
        Dim urlFrendUrl As String = Q("frend_url")
        Dim urlCityId As String = Q("s_city")
        If (Not String.IsNullOrEmpty(urlCity2) AndAlso Not String.Equals(urlCity2, HotelsFormat.UrlSlug(ResolvedCityUrl), StringComparison.Ordinal)) OrElse
           (hasStreetId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedStreetUrl), StringComparison.Ordinal)) OrElse
           (hasVokId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedVokUrlSlug), StringComparison.Ordinal)) OrElse
           (hasScienceId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, ScienceUrlSlug, StringComparison.Ordinal)) OrElse
           (hasMuseumId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, MuseumUrlSlug, StringComparison.Ordinal)) OrElse
           (hasHospitalId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, HospitalUrlSlug, StringComparison.Ordinal)) OrElse
           (hasMallId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, MallUrlSlug, StringComparison.Ordinal)) OrElse
           (hasHallId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, HallUrlSlug, StringComparison.Ordinal)) OrElse
           (hasAgencyId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, AgencyUrlSlug, StringComparison.Ordinal)) OrElse
           (hasEduId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, EduUrlSlug, StringComparison.Ordinal)) OrElse
           (hasStationId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, StationUrlSlug, StringComparison.Ordinal)) OrElse
           (hasVoenkomatId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, VoenkomatUrlSlug, StringComparison.Ordinal)) OrElse
           (hasComplexId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, ComplexUrlSlug, StringComparison.Ordinal)) OrElse
           (hasBathhouseId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, BathhouseUrlSlug, StringComparison.Ordinal)) OrElse
           (hasCourtId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.IsNullOrEmpty(ResolvedCourtUrlSlug) AndAlso
            Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedCourtUrlSlug), StringComparison.Ordinal)) OrElse
           (hasRestaurantId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, RestaurantUrlSlug, StringComparison.Ordinal)) OrElse
           (hasChurchId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, ChurchUrlSlug, StringComparison.Ordinal)) OrElse
           (hasZagsId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, ZagsUrlSlug, StringComparison.Ordinal)) OrElse
           (hasExpoId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.IsNullOrEmpty(ResolvedExpoUrlSlug) AndAlso
            Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedExpoUrlSlug), StringComparison.Ordinal)) OrElse
           (hasStadiumId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.IsNullOrEmpty(ResolvedStadiumUrlSlug) AndAlso
            Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedStadiumUrlSlug), StringComparison.Ordinal)) OrElse
           (hasTheaterId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, TheaterUrlSlug, StringComparison.Ordinal)) OrElse
           (hasNightClubId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.IsNullOrEmpty(ResolvedNightClubUrlSlug) AndAlso
            Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedNightClubUrlSlug), StringComparison.Ordinal)) OrElse
           (hasEmbassyId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.IsNullOrEmpty(ResolvedEmbassyUrlSlug) AndAlso
            Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedEmbassyUrlSlug), StringComparison.Ordinal)) OrElse
           (hasZooId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, ZooUrlSlug, StringComparison.Ordinal)) OrElse
           (hasFsinId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, FsinUrlSlug, StringComparison.Ordinal)) OrElse
           (hasFactoryId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, FactoryUrlSlug, StringComparison.Ordinal)) OrElse
           (hasMfcId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, MfcUrlSlug, StringComparison.Ordinal)) OrElse
           (hasMosqueId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, MosqueUrlSlug, StringComparison.Ordinal)) OrElse
           (hasParkId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, ParkUrlSlug, StringComparison.Ordinal)) OrElse
           (hasAquaParkId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.Equals(urlFrendUrl, AquaParkUrlSlug, StringComparison.Ordinal)) OrElse
           (hasVetkaId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.IsNullOrEmpty(ResolvedVetkaUrlSlug) AndAlso
            Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedVetkaUrlSlug), StringComparison.Ordinal)) OrElse
           (hasBeachId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.IsNullOrEmpty(ResolvedBeachUrlSlug) AndAlso
            Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedBeachUrlSlug), StringComparison.Ordinal)) OrElse
           (hasAreaId AndAlso Not String.IsNullOrEmpty(urlFrendUrl) AndAlso Not String.IsNullOrEmpty(ResolvedDistrictUrlSlug) AndAlso
            Not String.Equals(urlFrendUrl, HotelsFormat.UrlSlug(ResolvedDistrictUrlSlug), StringComparison.Ordinal)) OrElse
           (Not String.IsNullOrEmpty(urlCityId) AndAlso urlCityId <> ResolvedCityId.ToString(CultureInfo.InvariantCulture)) Then
            Dim canonicalUrl As String = CanonicalPath()
            Dim extraQuery As String = BuildRedirectQueryString()
            If extraQuery.Length > 0 Then
                canonicalUrl &= "?" & extraQuery
            End If
            Response.RedirectPermanent(canonicalUrl, True)
            Return
        End If

        Dim lat As Double = effectiveLat
        Dim lng As Double = effectiveLng
        ResolvedLat = lat
        ResolvedLng = lng

        Dim radius As Double
        Dim radiusFromQuery As Boolean = HotelsDb.TryParseInvariant(Q("radius"), radius) AndAlso radius > 0
        If Not radiusFromQuery Then
            radius = defaultRadius
        End If
        ' Потолок — и для ?radius= из адреса: иначе ссылка с radius=100 обходила бы
        ' ограничение и выдавала гостиницы за сотню километров от города.
        If radius > MaxRadiusKm Then
            radius = MaxRadiusKm
        End If

        Dim pageNumber As Integer
        If Not Integer.TryParse(Q("page"), pageNumber) OrElse pageNumber < 1 Then
            pageNumber = 1
        End If

        HasSearched = True
        ' Всегда считаем bigdata-выдачу — она заполняет счётчики фильтров в сайдбаре
        ' (Тип/Звёздность/Удобства, AvailableStarCounts и т.п.), нужные независимо от того,
        ' какой список сейчас показывается (см. ниже про LandingYandexActive).
        BindResults(lat, lng, radius, pageNumber)

        ' 31.12.2026: для метро и ТЦ базовый максимум 3 км. Если на этом радиусе нашлось
        ' меньше 15 объектов — один раз повторяем поиск с максимумом 5 км. Явно
        ' переданный ?radius= уважаем и не расширяем.
        If usesSmallBaseRadius AndAlso Not radiusFromQuery AndAlso radius < 5.0 AndAlso
           ResolvedHotelsFoundCount < 15 Then
            radius = 5.0
            BindResults(lat, lng, radius, pageNumber)
        End If

        If ShouldUseLiveYandexSearch() Then
            LandingYandexActive = True
            ' pnlEmpty ("Отели не найдены. Измените радиус или фильтры.") относится к
            ' bigdata-выдаче — в живом режиме у пустой выдачи своё сообщение прямо в разметке
            ' (см. rptYandexHotels/Else в Landing.aspx), поэтому скрываем.
            pnlEmpty.Visible = False

            ' Владикавказ (city_id 65) и — с 16.12.2026 — ВСЕ лендинги: на первой загрузке
            ' (обычный GET) страницу отдаём сразу, без ожидания живого поиска, — со
            ' скелетоном списка. Сам запрос к hotels/search страница делает следом по AJAX
            ' (landing.js → ajaxNavigate с заголовком X-Requested-With), список подменяется
            ' на месте. Раньше здесь её задерживал ответ партнёра на 5–20 секунд.
            '
            ' AJAX-запросы фильтров/пагинации (заголовок есть) идут обычным путём — их
            ' результат сразу и есть то, что нужно показать.
            '
            ' Живой список из API подгружается всегда асинхронно (AJAX). Поисковый робот
            ' JavaScript не выполняет, поэтому списка не видит вовсе — и это то, что нужно:
            ' в HTML для робота (см. Landing.aspx, IsSearchCrawlerUserAgent) нет ни карточек,
            ' ни скелетона, ни блока загрузки, остаются h1, title, meta description и
            ' сниппет. Раньше роботу отдавался список серверно — от этого и был долгий пинг.
            Dim isAjaxRequest As Boolean =
                String.Equals(Request.Headers("X-Requested-With"), "XMLHttpRequest", StringComparison.OrdinalIgnoreCase) OrElse
                Q("ajax") = "1"

            If Not isAjaxRequest Then
                LandingLiveDeferred = True
            Else
                ' Пейджер/lblPageInfo, которые уже выставил BindResults выше — про bigdata-выдачу,
                ' а показываем сейчас YandexResults, поэтому пересчитываем те же общие поля (пейджер
                ' в разметке общий для обеих веток) под фактически показанный список — иначе после
                ' фильтрации по звёздам/цене пагинация продолжала бы отражать не то, что видно.
                BindYandexFilteredResults(lat, lng, radius, pageNumber)
            End If
        End If

        ' 30.12.2026: форма показывает тот радиус, который реально использован для выдачи.
        ' Иначе на метро-лендинге description обещал 3 км, а input в форме стоял 10 км.
        If ResolvedEffectiveRadiusKm > 0 Then
            SearchFormControl.DefaultRadius = ResolvedEffectiveRadiusKm.ToString(CultureInfo.InvariantCulture)
        End If

        ' Письмо — последним делом: к этому мигу показанный список уже собран, и в письмо
        ' уйдёт ровно он.
        ' Блок «Гостиницы на этой улице» — общий Repeater для обеих веток выдачи.
        rptStreetMatched.DataSource = StreetMatchedHotels
        rptStreetMatched.DataBind()

        HandleMailRequest()
    End Sub

    ''' <summary>
    ''' true — если среди фильтров есть звёзды и/или цена (единственные два, совместимые с
    ''' hotels/search API Яндекса напрямую) И при этом НЕ отмечены тип размещения/удобства
    ''' (их словарь — bigdata, с Яндексом не совпадает, тихо игнорировать выбор пользователя
    ''' нельзя — см. комментарий у LandingYandexActive). geo_id должен быть резолвлен
    ''' (ResolveLandingGeoId) — без него hotels/search не запросить.
    ''' </summary>
    Private Function ShouldUseLiveYandexSearch() As Boolean
        ' ?action=online — решение владельца 29.12.2026: принудительно включить живую
        ' подгрузку гостиниц из API Яндекса на ЛЮБОМ лендинге (город, район, улица, …).
        ' Без параметра всё по-прежнему: российские города — статика, остальные — как
        ' решали прежние проверки. Проверка стоит до всех исключений, в том числе до
        ' стран Островка: параметр — для проверки/показа именно яндексовской выдачи.
        If IsOnlineActionRequest() Then
            Return LandingGeoId > 0
        End If

        ' Страны Островка — никогда. Яндекс их не продаёт: на минской странице поиск у него
        ' отвечал пустотой, и лендинг показывал «Отели не найдены. Измените звёзды или цену»,
        ' хотя в заголовке той же страницы стояло «найдено 101 гостиниц, цены от 185 BYN» —
        ' заголовок собран по нашей выдаче, которая отработала до переключения. Снаружи это
        ' выглядело как сломанный фильтр цены: до него страница показывала гостиницы, после
        ' него — пустоту.
        '
        ' Терять тут нечего: у этих стран на лендинге и так живые цены партнёра (см.
        ' ApplyOstrovokLivePrices), и фильтр цены отбирает именно по ним (OstrovokLiveHidsCsv).
        '
        ' Чего эта ветка стоит честно сказать: живая цена у них спрашивается на сутки
        ' «завтра-послезавтра», а не на выбранные в форме даты. Выбор дат на такой странице
        ' меняет ссылку на партнёра, но не цены на карточках. Увести их в живой поиск по
        ' датам — отдельная работа, и делать её надо в сторону Островка, а не Яндекса.
        If UsesOstrovokFeed() Then
            Return False
        End If

        ' Решение владельца 16.12.2026: на ВСЕХ лендингах список гостиниц берётся прямо из
        ' hotels/search партнёрского API (как было сделано для /vladikavkaz/65). Дата/гости —
        ' из адреса, если человек их выбирал, иначе сегодня-завтра и 1 взрослый.
        '
        ' Исключение — фильтры «тип размещения» и «удобства»: их словарь у Яндекса другой,
        ' чем у нас, и живым поиском не отбирается. С ними страница уходит в обычную
        ' bigdata-выдачу.
        '
        ' Решение владельца 19.12.2026: российские города возвращены на статику —
        ' bigdata.dbo.Hotels (процедура usp_LandingHotelSearch). Островок (и живой поиск
        ' вообще) у них отключён: список из Hotels отдаётся сразу, без AJAX-скелетона.
        If IsRussianCity() Then
            Return False
        End If

        Dim hasTypeOrAmenities As Boolean = ReadSelectedTypes().Count > 0 OrElse
            ReadSelectedAmenities().Count > 0

        Return LandingGeoId > 0 AndAlso Not hasTypeOrAmenities
    End Function

    ''' <summary>
    ''' ?action=online — владелец просит включить живую яндексовскую подгрузку на
    ''' конкретном открытом лендинге. Сравнение без учёта регистра и пробелов по краям;
    ''' без параметра или с другим значением всё работает как обычно.
    ''' </summary>
    Protected Function IsOnlineActionRequest() As Boolean
        Return String.Equals(Q("action").Trim(), "online", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Поисковый робот (по User-Agent). Нужен, чтобы отдать ему список гостиниц в HTML
    ''' сразу, а не скелетон: JavaScript робот не выполняет и карточек не увидит.
    ''' Список маркеров — по тем же ботам, что исключает IisLogStats (HourSkipAgents) и
    ''' пропускает заслонка (RateLimitBypassAgents), плюс Яндекс.Картинки: у всех
    ''' роботов Яндекса в UA есть yandex.com/bots, это основной признак.
    ''' </summary>
    Protected Function IsSearchCrawlerUserAgent() As Boolean
        Dim ua As String = Request.UserAgent
        If String.IsNullOrEmpty(ua) Then
            Return False
        End If

        Dim lower As String = ua.ToLowerInvariant()
        For Each marker As String In New String() {
            "yandexbot", "yandex.com/bots", "yandeximages", "yandexvideo",
            "googlebot", "googleother", "bingbot", "mail.ru_bot", "applebot", "petalbot",
            "duckduckbot", "semrushbot", "ahrefsbot"
        }
            If lower.Contains(marker) Then
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>
    ''' Мобильная версия лендинга (телефон/планшет): Request.Browser.IsMobileDevice
    ''' либо мобильный User-Agent. Нужно только для живого запроса — на мобильном
    ''' просим у API одно фото отеля (images_limit=1), чтобы не тянуть галереи.
    ''' </summary>
    Private Function IsMobileLandingClient() As Boolean
        Try
            If Request.Browser IsNot Nothing AndAlso Request.Browser.IsMobileDevice Then
                Return True
            End If
        Catch
        End Try

        Dim ua As String = Request.UserAgent
        If String.IsNullOrEmpty(ua) Then
            Return False
        End If

        Dim lower As String = ua.ToLowerInvariant()
        Return lower.Contains("mobile") OrElse lower.Contains("android") OrElse
               lower.Contains("iphone") OrElse lower.Contains("ipad") OrElse
               lower.Contains("ipod") OrElse lower.Contains("windows phone")
    End Function

    ''' <summary>
    ''' Живой запрос к hotels/search Партнёрского API Яндекс Путешествий по уже резолвленному
    ''' geo_id (см. ResolveLandingGeoId), с фильтрами по звёздам/цене. Даты/гости — фиксированные
    ''' (сегодня-завтра, 2 гостя, как и у карты в MapTempJson): у лендинга нет своей формы
    ''' с датами. distance/distance_desc — сортируем на своей стороне (API не умеет по расстоянию,
    ''' та же логика, что в Search_yandex.aspx.vb).
    ''' </summary>
    Private Sub BindYandexFilteredResults(lat As Double, lng As Double, radiusKm As Double, pageNumber As Integer)
        Dim oauthToken As String = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
        If String.IsNullOrEmpty(oauthToken) Then
            YandexErrorMessage = "В web.config не задан YandexTravelOAuthToken (раздел <appSettings>)."
            Return
        End If
        oauthToken = New String(oauthToken.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()

        Dim affiliateClid As String = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")
        Dim client As New YandexTravelClient(oauthToken, affiliateClid)

        ' Даты из адреса, если человек их выбирал (см. SelectedCheckInDate), иначе прежние
        ' сегодня-завтра. Цену именно на эти дни знает только живой поиск — ради этого всё и
        ' затевалось.
        '
        ' Владикавказ (city_id 65): всегда сегодня-завтра и 1 взрослый, 0 детей — так
        ' просил владелец (16.12.2026). Даты/гости из адреса для этой страницы не берём.
        Dim isVladikavkaz As Boolean = (ResolvedCityId = 65)

        ' Города Островка (Казань, Москва, Санкт-Петербург) — решение владельца 17.12.2026:
        ' лендинг всегда ищет гостиницы на сегодня-завтра, как и Владикавказ. И ссылка на
        ' Островок тогда несёт те же даты: раньше она собиралась из SelectedCheckInDate,
        ' который без дат в адресе давал «завтра-послезавтра», и карточка вела не на те
        ' сутки, за которые показана цена.
        ' ?action=online — принудительно Яндекса, поэтому город не считается островковым:
        ' ни выбор партнёра, ни фиксированные сегодня-завтра от этого не зависят.
        Dim isOstrovokCity As Boolean = IsOstrovokApiCity() AndAlso Not IsOnlineActionRequest()
        Dim checkInDate As Date = If(isVladikavkaz OrElse isOstrovokCity, DateTime.Today, If(SelectedCheckInDate(), DateTime.Today))
        Dim checkOutDate As Date = If(isVladikavkaz OrElse isOstrovokCity, DateTime.Today.AddDays(1), If(SelectedCheckOutDate(), DateTime.Today.AddDays(StayNights)))
        Dim checkIn As String = checkInDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        Dim checkOut As String = checkOutDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        Dim adults As Integer = If(isVladikavkaz, 1, SelectedAdults())

        ' В мобильной версии просим у Яндекса одно фото на отель (images_limit=1):
        ' меньше трафика в выдаче. Десктоп не меняется — там images_limit не передаём.
        Dim mobileImagesLimit As Integer? = Nothing
        If IsMobileLandingClient() Then
            mobileImagesLimit = 1
        End If

        Dim starsList As List(Of String) = ReadSelectedStars()

        ' ?debug=1 — диагностика живого поиска (как ShowYandexDebug на /online): показываем
        ' параметры запроса и сырой ответ hotels/search.
        ShowYandexDebug = (Q("debug") = "1")
        Dim rawSearchResponse As String = ""
        Dim rawSearchUrl As String = ""

        Dim priceMinValue As Double
        Dim priceMin As Double? = If(HotelsDb.TryParseInvariant(Q("pricemin"), priceMinValue), priceMinValue, CType(Nothing, Double?))
        Dim priceMaxValue As Double
        Dim priceMax As Double? = If(HotelsDb.TryParseInvariant(Q("pricemax"), priceMaxValue), priceMaxValue, CType(Nothing, Double?))

        Dim sortKey As String = CurrentSortKey()
        Dim orderBy As String = Nothing
        Select Case sortKey
            Case "price_asc"
                orderBy = "price-asc"
            Case "price_desc"
                orderBy = "price-desc"
        End Select

        ' Область поиска — тот же радиус, что у самой страницы. Без bbox запрос уходил по
        ' одному geo_id, то есть по всему городу/региону: стоило выбрать цену, и лендинг метро
        ' или стадиона показывал гостиницы с другого конца города, а на городской странице
        ' радиус (в том числе ограничение MaxRadiusKm) просто переставал действовать.
        '
        ' Для любого лендинга одного bbox мало: API внутри него отдаёт первые 50 по
        ' релевантности, а не ближайшие. В Москве при bbox 10 км вокруг Абельмановской
        ' улицы ближайшие отели в этот топ-50 не попали, и список начинался с 2,2 км, хотя
        ' в 1,2 км гостиницы есть. Поэтому ищем ступенями от малого bbox (0,5 → 1 → 2 → 3 →
        ' 5 → 10 → 20 → радиус страницы) и останавливаемся на первом, где набралось
        ' достаточно гостиниц: при малом bbox API отдаёт практически всё, что вокруг точки,
        ' и сортировка по расстоянию даёт настоящие ближайшие. Решение владельца 17.12.2026 —
        ' так на ВСЕХ лендингах (и на городских тоже: у города точка — центр города).
        ' Достаточно гостиниц: точечному лендингу хватает одной страницы (PageSize), городскому
        ' — трёх (PageSize * 3). Город с редкой сетью (Владикавказ) так и остаётся на своих 50 км,
        ' а плотный (Москва, Казань) останавливается на ближнем радиусе — где и набралось.
        ' 30.12.2026: страница стала 30, цели выросли следом (было 10 и 30) — иначе живая
        ' и точечная выдача не набрали бы даже одной полной страницы.
        Const PointLiveTargetCount As Integer = PageSize
        Const CityLiveTargetCount As Integer = PageSize * 3
        Dim liveTargetCount As Integer = If(LandingIsPoint, PointLiveTargetCount, CityLiveTargetCount)

        ' ---- Казань (city_id 3), Москва (1) и Санкт-Петербург (2): список гостиниц — из API
        ' Островка, а не из Яндекса (решение владельца 17.12.2026). В фиде Островка
        ' (PartnerFeed) российских гостиниц нет, поэтому не фид, а живые запросы к их API.
        ' Список тот же List(Of YandexHotel), поэтому карточки, фильтры, сортировка и
        ' пагинация ниже работают без изменений.
        ' ?action=online — именно Яндекс (владелец 29.12.2026), даже если город числится за Островком.
        Dim useOstrovokApi As Boolean = IsOstrovokApiCity() AndAlso OstrovokApiClient.IsConfigured() AndAlso Not IsOnlineActionRequest()
        Dim bboxLatDelta As Double = radiusKm / 111.0
        Dim bboxLngDelta As Double = radiusKm / (111.0 * Math.Max(0.1, Math.Cos(HotelsDb.ToRadians(lat))))

        If useOstrovokApi Then
            YandexResults = LoadOstrovokLandingHotels(lat, lng, checkIn, checkOut, adults, starsList, priceMin, priceMax)
            If ShowYandexDebug Then
                YandexDebugText = "=== список из API Островка ===" & vbCrLf &
                    "город: " & ResolvedCityName & " · country_id=" & ResolvedCountryId &
                    " · " & checkIn & " → " & checkOut & " · взрослых " & adults & vbCrLf &
                    "ошибка API: " & If(String.IsNullOrEmpty(YandexErrorMessage), "нет", YandexErrorMessage) & vbCrLf &
                    "отелей с описанием: " & YandexResults.Count & vbCrLf & vbCrLf
            End If
        End If

        ' Островок по городу ничего не дал (города нет в его выдаче — так, у Анадыря она
        ' пуста): тогда список берём по-старому, из Яндекса, чтобы лендинг не остался пустым.
        Dim ostrovokNoHotels As Boolean = useOstrovokApi AndAlso YandexResults.Count = 0 AndAlso
            String.IsNullOrEmpty(YandexErrorMessage)

        If (Not useOstrovokApi) OrElse ostrovokNoHotels Then
        Dim radiiToTry As New List(Of Double)
        ' Роботу ступени не нужны: он получает список серверно в СВОЁМ запросе, а каждая
        ' ступень — это запрос к API (у робота на один заход есть свой таймаут, и 8 вызовов
        ' подряд — 30+ секунд, чего он может не дождаться). Ему — один запрос в радиусе
        ' страницы, как было до ступеней; живому посетителю — ступени с накоплением.
        If Not IsSearchCrawlerUserAgent() Then
            For Each pointStep As Double In New Double() {0.5, 1.0, 2.0, 3.0, 5.0, 10.0, 20.0}
                If pointStep < radiusKm Then
                    radiiToTry.Add(pointStep)
                End If
            Next
        End If
        radiiToTry.Add(radiusKm)

        Dim liveRadiusKm As Double = radiusKm
        Dim liveHotels As New List(Of YandexHotel)()
        Dim liveHotelIds As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim radiiTried As New List(Of String)()

        For Each candidateRadius As Double In radiiToTry
            Dim stepLatDelta As Double = candidateRadius / 111.0
            Dim stepLngDelta As Double = candidateRadius / (111.0 * Math.Max(0.1, Math.Cos(HotelsDb.ToRadians(lat))))

            Dim attempt As List(Of YandexHotel) = client.SearchHotels(LandingGeoId, checkIn, checkOut, adults,
                lat - stepLatDelta, lng - stepLngDelta,
                lat + stepLatDelta, lng + stepLngDelta,
                orderBy:=orderBy, starsList:=starsList, minPrice:=priceMin, maxPrice:=priceMax, imagesLimit:=mobileImagesLimit)

            If attempt.Count = 0 Then
                ' Первая попытка иногда возвращает пустую выдачу даже для валидного запроса
                ' (не ошибка API) — та же логика устойчивости, что в HandleYandexSearch.
                attempt = client.SearchHotels(LandingGeoId, checkIn, checkOut, adults,
                    lat - stepLatDelta, lng - stepLngDelta,
                    lat + stepLatDelta, lng + stepLngDelta,
                    orderBy:=orderBy, starsList:=starsList, minPrice:=priceMin, maxPrice:=priceMax, imagesLimit:=mobileImagesLimit)
            End If

            For Each hotel As YandexHotel In attempt
                hotel.DistanceKm = HotelsDb.HaversineDistanceKm(lat, lng, hotel.Latitude, hotel.Longitude)
            Next

            ' Те же фильтры, что и у финальной выдачи (круг, а не квадрат bbox; фото, цена) —
            ' «набралось достаточно» значит ровно то, что увидит человек, включая все типы.
            Dim filteredAttempt As List(Of YandexHotel) = attempt.
                Where(Function(h) h.DistanceKm.HasValue AndAlso h.DistanceKm.Value <= candidateRadius).
                Where(Function(h) Not String.IsNullOrEmpty(h.ImageUrl)).
                Where(Function(h) h.Price.HasValue).
                ToList()

            ' НАКАПЛИВАЕМ результаты всех ступеней, а не берём последнюю: у Яндекса в
            ' каждом bbox свои первые 50 по релевантности, и при большем радиусе самые
            ' близкие отели из него выпадают. Так было у Киевского вокзала: на 0,5 км
            ' четыре гостиницы в 135–177 м, а на 2 км (где набралось 18) их в топ-50 уже
            ' нет — список начинался с 954 м. Объединение по hotel_id возвращает их.
            For Each hotel As YandexHotel In filteredAttempt
                If Not liveHotelIds.Contains(hotel.HotelId) Then
                    liveHotelIds.Add(hotel.HotelId)
                    liveHotels.Add(hotel)
                End If
            Next

            radiiTried.Add(String.Format(CultureInfo.InvariantCulture, "{0} км: {1} (всего {2})",
                candidateRadius.ToString("0.#", CultureInfo.InvariantCulture), filteredAttempt.Count, liveHotels.Count))

            liveRadiusKm = candidateRadius

            If liveHotels.Count >= liveTargetCount Then
                Exit For
            End If
        Next

        YandexResults = liveHotels
        radiusKm = liveRadiusKm

        If ShowYandexDebug Then
            rawSearchResponse = client.LastRawResponse
            rawSearchUrl = client.LastRequestUrl
            YandexDebugSteps = String.Join(" · ", radiiTried)
        End If
        End If

        ' Расстояние до точки лендинга — и для Яндекса, и для Островка: по нему идут
        ' фильтр радиуса, сортировка и подпись в карточке.
        For Each hotel As YandexHotel In YandexResults
            hotel.DistanceKm = HotelsDb.HaversineDistanceKm(lat, lng, hotel.Latitude, hotel.Longitude)
        Next

        ' Углы прямоугольника — точным расстоянием, как и в локальной ветке (там это делает
        ' процедура). До подсчёта total/пагинации, по той же причине, что фильтры фото и цены ниже.
        If radiusKm > 0 Then
            YandexResults = YandexResults.
                Where(Function(h) h.DistanceKm.HasValue AndAlso h.DistanceKm.Value <= radiusKm).
                ToList()
        End If

        ' Без фото гостиницу вообще не показываем на лендинге — фильтруем YandexResults ЦЕЛИКОМ,
        ' до пагинации ниже (totalCount/totalPages должны считаться уже без таких гостиниц, иначе
        ' пейджер обещал бы больше страниц, чем реально показывается). В локальной ветке
        ' (BindResults) тот же фильтр — уже внутри SQL-процедуры, см.
        ' fix_usp_LandingHotelSearch_facet_counts.sql.
        YandexResults = YandexResults.Where(Function(h) Not String.IsNullOrEmpty(h.ImageUrl)).ToList()

        ' Без цены гостиницу тоже не показываем — та же причина (фильтр до подсчёта total/пагинации).
        YandexResults = YandexResults.Where(Function(h) h.Price.HasValue).ToList()

        ' 01.01.2027: апартаменты и квартиры больше не скрываем — на лендингах сразу
        ' показываются все типы размещения, наравне с отелями. Тип остаётся в сайдбаре
        ' обычным фильтром; локальная SQL-ветка также больше не исключает их по умолчанию.

        Select Case sortKey
            Case "distance_desc"
                YandexResults = YandexResults.OrderByDescending(Function(h) h.DistanceKm).ToList()
            Case "rating_desc"
                ' Живая ветка не знает orderBy рейтинга: сортируем после склейки
                ' ступеней. Без оценки — в конце, тай-брейк по расстоянию.
                YandexResults = YandexResults.OrderByDescending(Function(h) If(h.Rating.HasValue, h.Rating.Value, -1.0)).
                    ThenBy(Function(h) h.DistanceKm).ToList()
            Case "price_asc"
                ' Сортировать здесь, а не доверять порядку API: выдача собрана объединением
                ' НЕСКОЛЬКИХ ступеней радиуса (см. выше liveHotels), и каждый запрос sorted
                ' по цене только внутри своего bbox. При склейке шагов дешёвый отель из
                ' второго шага вставал после дорогих из первого. Живой случай 29.12.2026:
                ' в /sochi/19?action=online цены шли … 4329, затем 900. Та же ошибка была
                ' и у Островка, если его список не отсортирован.
                YandexResults = YandexResults.OrderBy(Function(h) h.Price.Value).ToList()
            Case "price_desc"
                YandexResults = YandexResults.OrderByDescending(Function(h) h.Price.Value).ToList()
            Case Else
                YandexResults = YandexResults.OrderBy(Function(h) h.DistanceKm).ToList()
        End Select

        ' Блок «Гостиницы на этой улице»: берём отели напрямую из bigdata.dbo.Hotels
        ' по street_id = ResolvedStreetId (индекс IX_Hotels_street_id). Без повторного
        ' вызова usp_LandingHotelSearch на всю выдачу — иначе страница становилась ~400 ms.
        Dim matchedStreetHotelIds As HashSet(Of String) = LoadStreetMatchedHotels(lat, lng)

        ' Эти отели уже показаны в блоке над списком — из основного списка их убираем.
        ' Основной список листаем из оставшихся (mainResults), а totalCount оставляем
        ' общим: «Всего найдено» и H1 считают и блок тоже.
        Dim mainResults As List(Of YandexHotel) = YandexResults
        If matchedStreetHotelIds.Count > 0 Then
            mainResults = YandexResults.Where(Function(h) Not matchedStreetHotelIds.Contains(h.HotelId)).ToList()
        End If
        ' Пагинация — API отдаёт весь список одним ответом (без токена следующей страницы для
        ' этого набора параметров), поэтому листаем в памяти уже загруженный YandexResults, тем
        ' же способом, что и живой поиск на Search_yandex.aspx.vb (см. HandleYandexSearch —
        ' там тот же Skip/Take по полностью загруженному списку). Поля пейджера (CurrentPageNumber
        ' и т.п.) общие с bigdata-веткой (см. BindResults) — здесь просто перезаписываем их под
        ' фактически показанный список, т.к. в разметке пейджер один на обе ветки.
        Dim totalCount As Integer = YandexResults.Count
        Dim totalPages As Integer = Math.Max(1, CInt(Math.Ceiling(mainResults.Count / CDbl(PageSize))))

        If ShowYandexDebug AndAlso (Not useOstrovokApi OrElse ostrovokNoHotels) Then
            Dim dbg As New System.Text.StringBuilder()
            dbg.AppendLine("=== запрос живого поиска ===")
            dbg.AppendLine("geo_id=" & LandingGeoId & " · checkin=" & checkIn & " · checkout=" & checkOut &
                           " · adults=" & adults & " · radius=" & radiusKm.ToString("0.#", CultureInfo.InvariantCulture) & " км")
            dbg.AppendLine("bbox=" &
                (lng - bboxLngDelta).ToString("0.######", CultureInfo.InvariantCulture) & "," &
                (lat - bboxLatDelta).ToString("0.######", CultureInfo.InvariantCulture) & "~" &
                (lng + bboxLngDelta).ToString("0.######", CultureInfo.InvariantCulture) & "," &
                (lat + bboxLatDelta).ToString("0.######", CultureInfo.InvariantCulture))
            dbg.AppendLine("sort=" & If(String.IsNullOrEmpty(sortKey), "(по умолчанию)", sortKey) &
                           " · stars=" & String.Join("|", starsList) &
                           " · pricemin=" & If(priceMin.HasValue, priceMin.Value.ToString(CultureInfo.InvariantCulture), "") &
                           " · pricemax=" & If(priceMax.HasValue, priceMax.Value.ToString(CultureInfo.InvariantCulture), ""))
            dbg.AppendLine("adults: " & adults & " · " & If(rawSearchUrl <> "", rawSearchUrl, "(адрес не сохранён)"))
            If YandexDebugSteps <> "" Then
                dbg.AppendLine("ступени радиуса: " & YandexDebugSteps)
            End If
            dbg.AppendLine()
            dbg.AppendLine("=== сырой ответ hotels/search (как отдал Яндекс) ===")
            dbg.AppendLine(rawSearchResponse)
            dbg.AppendLine()
            dbg.AppendLine("=== после фильтров лендинга (фото, цена; все типы, включая апартаменты) ===")
            dbg.AppendLine("отелей: " & totalCount & " · страниц: " & totalPages)
            YandexDebugText = dbg.ToString()
        End If

        ' Цифры для h1 и meta description (SearchResultFacts) по умолчанию берутся из
        ' bigdata-выдачи, которую посчитал BindResults. В живой ветке список другой — из
        ' API Яндекса, — и заголовок «найдено 84, цены от 633 ₽» рядом с 50 карточками от
        ' 4 150 ₽ выглядел как статичный фид. Перезаписываем их под фактически показанный
        ' список: тот же счёт, та же минимальная цена и валюта карточек.
        ResolvedHotelsFoundCount = totalCount
        ResolvedMinPriceFound = Nothing
        ResolvedMinPrice3KmFound = Nothing

        ' Радиус в заголовке — тот, что реально пошёл в bbox живого поиска. Раньше здесь
        ' оставалось число из bigdata-процедуры (у Москвы 3 км, у Петербурга 1 км), и
        ' заголовок противоречил списку: гостиницы искались в 50 км, а подпись говорила 3.
        ResolvedEffectiveRadiusKm = radiusKm

        For Each counted As YandexHotel In YandexResults
            If counted.Price.HasValue AndAlso
               (Not ResolvedMinPriceFound.HasValue OrElse counted.Price.Value < ResolvedMinPriceFound.Value) Then
                ResolvedMinPriceFound = counted.Price.Value
            End If
        Next

        Dim clampedPageNumber As Integer = pageNumber
        If clampedPageNumber > totalPages Then
            clampedPageNumber = totalPages
        End If
        If clampedPageNumber < 1 Then
            clampedPageNumber = 1
        End If

        Dim pageItems As List(Of YandexHotel) = mainResults.
            Skip((clampedPageNumber - 1) * PageSize).
            Take(PageSize).
            ToList()

        ' Карточки живого поиска приходят от API Яндекса, и в bigdata.dbo.Hotels такой
        ' гостиницы может не быть вовсе — а наша страница /hotel/{hotel_id} строится только
        ' по bigdata и на незнакомый id отвечает 404 "Гостиница не найдена". Поэтому для
        ' городов из OwnHotelPageCityIds заранее спрашиваем, какие из показываемых id в
        ' bigdata есть (тем же FetchBigDataHotelsByIds, которым Search_yandex.aspx.vb
        ' подтягивает к выдаче Яндекса локальные данные), и свою ссылку ставим только им —
        ' остальные карточки, как и раньше, ведут к партнёру (см. HotelCardLink).
        ' Запрос один на страницу выдачи и только в этих городах; у ветки bigdata набор
        ' остаётся Nothing — там id заведомо свой.
        If UsesOwnHotelPageLinks() Then
            Dim knownById = HotelsDb.FetchBigDataHotelsByIds(
                pageItems.Select(Function(h) h.HotelId).ToList())
            OwnHotelPageKnownIds = New HashSet(Of String)(knownById.Keys, StringComparer.OrdinalIgnoreCase)
        End If

        SetWalkZoneDividerIndex(pageItems.Select(Function(h) h.DistanceKm))
        rptYandexHotels.DataSource = pageItems
        rptYandexHotels.DataBind()

        CurrentPageNumber = clampedPageNumber
        TotalPagesCount = totalPages

        If totalCount = 0 Then
            lblPageInfo.Text = ""
        Else
            lblPageInfo.Text = String.Format("Всего найдено: {0}", totalCount)
            HasPrevPage = (clampedPageNumber > 1)
            HasNextPage = (clampedPageNumber < totalPages)
            PrevPageUrl = PageUrl(clampedPageNumber - 1)
            NextPageUrl = PageUrl(clampedPageNumber + 1)
        End If
    End Sub

    ''' <summary>
    ''' Сколько описаний гостиниц Островка (hotel/info) разрешено запросить за один поиск
    ''' лендинга. У Островка лимит частоты (порядка десяти запросов в минуту), и по России
    ''' описания иначе нечем получить: в фиде PartnerFeed российских гостиниц нет.
    ''' Кэшируются в базе (OstrovokHotelInfo) и копятся от запроса к запросу.
    ''' </summary>
    Private Const OstrovokLandingInfoLimit As Integer = 20

    ''' <summary>
    ''' Города, чьи лендинги ведём через API Островка, а не через Яндекс. По решению
    ''' владельца 17.12.2026 это были Казань (3), Москва (1) и Санкт-Петербург (2), а
    ''' 18.12.2026 — все города России: страна определяется по ISO-коду справочника
    ''' ("RU"), поэтому добавление города в список больше не нужно. Страны Островка
    ''' (Беларусь и другие) сюда не попадают — у них свой путь через фид, UsesOstrovokFeed.
    ''' </summary>
    Private Shared ReadOnly OstrovokApiCityIds As New HashSet(Of Integer) From {1, 2, 3}

    Private Function IsOstrovokApiCity() As Boolean
        If OstrovokApiCityIds.Contains(ResolvedCityId) Then
            Return True
        End If

        Return String.Equals(HotelsDb.GetCountryIsoCode(ResolvedCountryId), "RU", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Российский город: страна по ISO-коду справочника ("RU"). Решение владельца
    ''' 19.12.2026 — лендинги российских городов снова берут список гостиниц из статики:
    ''' bigdata.dbo.Hotels (usp_LandingHotelSearch), без живого поиска и без Островка.
    ''' </summary>
    Private Function IsRussianCity() As Boolean
        Return String.Equals(HotelsDb.GetCountryIsoCode(ResolvedCountryId), "RU", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Сколько описаний Островка достаточно накопить, чтобы перестать их догружать на
    ''' каждом заходе. Выдача лендинга — 10–20 карточек на страницу, и 300 описаний с
    ''' запасом покрывают первые страницы; дальше лимит частоты API тратить незачем.
    ''' </summary>
    Private Const OstrovokLandingInfoTarget As Integer = 300


    ''' <summary>
    ''' Казань (city_id 3), Москва (1) и Санкт-Петербург (2): живой список гостиниц из API
    ''' Островка вместо hotels/search Яндекса — решение владельца 17.12.2026. В фиде
    ''' Островка (bigdata.dbo.PartnerFeed) российских гостиниц нет, поэтому берём из их API:
    ''' цены, номера и питание — из search/serp/geo (или serp/region, если у города есть
    ''' region_id Островка), а статику (название, адрес, координаты, фото, звёзды) — из
    ''' кэша описаний (OstrovokHotelInfo) и запросом hotel/info к API: в ответе поиска её
    ''' нет вовсе. Возвращает тот же List(Of YandexHotel), поэтому карточки, фильтры и
    ''' пагинация дальше не меняются.
    ''' </summary>

    Private Function LoadOstrovokLandingHotels(lat As Double, lng As Double, checkIn As String, checkOut As String,
                                               adults As Integer, starsList As List(Of String),
                                               priceMin As Double?, priceMax As Double?) As List(Of YandexHotel)
        Dim result As New List(Of YandexHotel)()
        Dim currency As String = SelectedOstrovokCurrency()
        Dim client As New OstrovokApiClient()

        Dim regionId As Integer = 0
        If OstrovokApiClient.PrefersRegionSearch() Then
            regionId = HotelsDb.FindOstrovokRegionId(ResolvedCityName, ResolvedCountryId)
        End If

        Dim serp As List(Of OstrovokSerpHotel)
        If regionId > 0 Then
            serp = client.SearchSerpRegion(regionId, checkIn, checkOut, adults, New List(Of Integer)(),
                                           OstrovokApiClient.Residency(), OstrovokApiClient.Language(), currency)
        Else
            serp = client.SearchSerpGeo(lat, lng, OstrovokApiClient.GeoRadius(), checkIn, checkOut, adults,
                                        New List(Of Integer)(), OstrovokApiClient.Residency(),
                                        OstrovokApiClient.Language(), currency)
        End If

        If Not String.IsNullOrEmpty(client.LastError) Then
            YandexErrorMessage = If(OstrovokApiClient.IsConfigured(), client.LastError,
                                    "Не удалось получить цены у партнёра. Попробуйте повторить поиск через минуту.")
            Return result
        End If

        If serp Is Nothing OrElse serp.Count = 0 Then
            Return result
        End If

        ' Даты ссылки — ровно те, что ушли в поиск (checkIn/checkOut уже с учётом
        ' сегодня-завтра по умолчанию). SelectedCheckInDate() здесь не годится: без дат в
        ' адресе он возвращает Nothing, и ссылка на Островок получала «завтра-послезавтра»
        ' вместо показанных суток.
        Dim checkInDate As DateTime? = DateTime.ParseExact(checkIn, "yyyy-MM-dd", CultureInfo.InvariantCulture)
        Dim checkOutDate As DateTime? = DateTime.ParseExact(checkOut, "yyyy-MM-dd", CultureInfo.InvariantCulture)

        ' Статика по hid из нашей выгрузки фида — по России её нет, но у стран, где фид
        ' есть, этот путь даёт описания без запросов к hotel/info. По России запрос в фид
        ' не делаем вовсе: он всё равно вернёт пусто, а на ~1800 hid это полсекунды.
        Dim staticByHid As Dictionary(Of String, BigDataHotel) =
            If(HotelsDb.UsesOstrovokFeed(ResolvedCountryId),
               HotelsDb.FetchPartnerFeedHotelsByHids(serp.Select(Function(h) h.Hid).ToList(),
                                                     ResolvedCountryId, checkInDate, checkOutDate, adults, currency),
               New Dictionary(Of String, BigDataHotel)(StringComparer.OrdinalIgnoreCase))

        Dim missing As List(Of OstrovokSerpHotel) = serp.
            Where(Function(h) staticByHid Is Nothing OrElse Not staticByHid.ContainsKey(h.Hid)).ToList()

        Dim infoByHid As Dictionary(Of String, OstrovokStaticHotel) =
            HotelsDb.FetchOstrovokInfoByHids(missing.Select(Function(h) h.Hid).ToList())
        If infoByHid Is Nothing Then
            infoByHid = New Dictionary(Of String, OstrovokStaticHotel)(StringComparer.OrdinalIgnoreCase)
        End If

        ' Старые записи кэша (сделанные до исправления разбора hotel/info: адрес и координаты
        ' лежат в data, а не в location) пришли без координат — считаем их отсутствующими,
        ' чтобы описание запросилось заново.
        For Each staleKey As String In infoByHid.
            Where(Function(kv) kv.Value Is Nothing OrElse kv.Value.Latitude = 0 OrElse kv.Value.Longitude = 0).
            Select(Function(kv) kv.Key).ToList()
            infoByHid.Remove(staleKey)
        Next

        ' Чего нет в кэше — спрашиваем у API (hotel/info), не больше OstrovokLandingInfoLimit
        ' за запрос и только пока описаний мало (OstrovokLandingInfoTarget). Запрошенные
        ' складываем в базу (OstrovokHotelInfo) — от запроса к запросу выдача наполняется.
        ' 01.01.2027: квартиры и апартаменты больше не отсекаются и не откладываются в
        ' конец очереди — лендинг показывает все типы сразу, поэтому порядок выдачи
        ' Островка сохраняем как есть.
        Dim needInfo As List(Of OstrovokSerpHotel) = missing.
            Where(Function(h) Not infoByHid.ContainsKey(h.Hid) AndAlso Not String.IsNullOrEmpty(h.IdSlug)).
            Take(OstrovokLandingInfoLimit).ToList()

        If needInfo.Count > 0 AndAlso infoByHid.Count < OstrovokLandingInfoTarget Then
            Dim parallelOptions As New System.Threading.Tasks.ParallelOptions()
            parallelOptions.MaxDegreeOfParallelism = 6
            Dim fetched As New List(Of OstrovokStaticHotel)()

            Try
                System.Threading.Tasks.Parallel.ForEach(needInfo, parallelOptions,
                    Sub(candidate As OstrovokSerpHotel)
                        Dim info As OstrovokStaticHotel = New OstrovokApiClient().HotelInfo(candidate.IdSlug)
                        If info IsNot Nothing Then
                            If String.IsNullOrEmpty(info.Hid) Then
                                info.Hid = candidate.Hid
                            End If
                            SyncLock fetched
                                fetched.Add(info)
                            End SyncLock
                        End If
                    End Sub)
            Catch
                ' Один сбойный запрос не должен ронять выдачу: что успело прийти — покажем.
            End Try

            For Each info As OstrovokStaticHotel In fetched
                HotelsDb.StoreOstrovokInfo(info)
                infoByHid(info.Hid) = info
            Next
        End If

        For Each offer As OstrovokSerpHotel In serp
            Dim feedHotel As BigDataHotel = Nothing
            Dim hotel As YandexHotel = Nothing

            If staticByHid IsNot Nothing AndAlso
               staticByHid.TryGetValue(offer.Hid, feedHotel) AndAlso feedHotel IsNot Nothing Then
                hotel = New YandexHotel()
                hotel.Name = feedHotel.Name
                hotel.Address = feedHotel.Address
                hotel.CityName = feedHotel.City
                hotel.Stars = feedHotel.Stars
                hotel.AccommType = If(feedHotel.TypeHotel, "")
                hotel.Latitude = feedHotel.Latitude
                hotel.Longitude = feedHotel.Longitude
                hotel.ImageUrls = feedHotel.ImageUrls
                hotel.ImageUrl = feedHotel.ImageUrl
                hotel.LandingUrl = HotelsFormat.WithYandexErid(feedHotel.HotelUrl)
                hotel.LocalMatch = feedHotel
            Else
                Dim info As OstrovokStaticHotel = Nothing
                If infoByHid.TryGetValue(offer.Hid, info) AndAlso info IsNot Nothing Then
                    hotel = New YandexHotel()
                    hotel.Name = info.Name
                    hotel.Address = info.Address
                    hotel.CityName = info.CityName
                    hotel.Stars = info.Stars
                    hotel.AccommType = If(info.Kind, "")
                    hotel.Latitude = info.Latitude
                    hotel.Longitude = info.Longitude
                    ' Галерея карточки рассчитана на 8 кадров, как у Яндекса (там их top8): у
                    ' Островка в описании снимков бывает по три десятка, и с ними полоса точек
                    ' расползалась под фото, а лента становилась в разы шире. Берём первые восемь.
                    hotel.ImageUrls = If(info.ImageUrls Is Nothing, New List(Of String)(), info.ImageUrls.Take(8).ToList())
                    hotel.Rating = info.Rating
                    If hotel.ImageUrls.Count > 0 Then
                        hotel.ImageUrl = hotel.ImageUrls(0)
                    End If
                    hotel.LandingUrl = HotelsFormat.OstrovokRoomsUrl(offer.Hid, checkInDate, checkOutDate,
                                                                     adults, currency, info.IdSlug)
                End If
            End If

            If hotel Is Nothing Then
                Continue For
            End If

            hotel.HotelId = offer.Hid
            hotel.Price = offer.TotalPrice
            hotel.Currency = offer.Currency
            hotel.RoomTypeName = offer.RoomName
            hotel.MealTypeName = OstrovokApiClient.MealLabel(offer.MealToken)

            result.Add(hotel)
        Next

        ' Звёзды — постфильтром, как и в ветке Яндекса: API фильтрами не сужает.
        If starsList IsNot Nothing AndAlso starsList.Count > 0 Then
            result = result.Where(Function(h) starsList.Contains(h.Stars.ToString(CultureInfo.InvariantCulture))).ToList()
        End If

        Return result
    End Function

    ' ---- GET-параметры и построение ссылок (пагинация/сортировка/сброс фильтров) ----

    Protected Function Q(key As String) As String
        Dim overrideValue As String = Nothing
        If QueryOverrides.TryGetValue(key, overrideValue) Then
            Return overrideValue
        End If
        Dim v As String = Request.QueryString(key)
        If v Is Nothing Then
            Return ""
        End If
        Return v
    End Function

    Protected Function QH(key As String, Optional defaultValue As String = "") As String
        Dim v As String = Q(key)
        If String.IsNullOrEmpty(v) Then
            v = defaultValue
        End If
        Return HttpUtility.HtmlEncode(v)
    End Function

    ''' <summary>
    ''' URL-сегмент для объекта таблицы vok: "vokzal" для ЖД вокзала (vok_type=1), "aeroport"
    ''' для аэропорта (vok_type=2). Используется в CanonicalPath и RenderBreadcrumbs.
    ''' </summary>
    Private Function VokUrlSegment() As String
        Return If(ResolvedVokType = 2, "aeroport", "vokzal")
    End Function

    ''' <summary>Подпись хлебной крошки каталога — "Аэропорты" или "Вокзалы", см. VokUrlSegment.</summary>
    Private Function VokCatalogLabel() As String
        Return If(ResolvedVokType = 2, "Аэропорты", "Вокзалы")
    End Function

    ''' <summary>
    ''' Как назвать вокзал или аэропорт в плашке расстояния на карточке: подставляется в
    ''' "700 м до ...", поэтому слово-тип нужно в родительном падеже — "до вокзала", "до
    ''' аэропорта".
    '''
    ''' Слово-тип дописывается, только если его нет в самом названии. В справочнике
    ''' встречается и то и другое: у одних записей тип входит в название ("Ленинградский
    ''' вокзал"), у других нет ("Шереметьево"). Без этой проверки у первых выходило бы
    ''' "до вокзала Ленинградский вокзал".
    ''' </summary>
    Private Function VokDistanceLabel() As String
        Dim bareWord As String = If(ResolvedVokType = 2, "аэропорт", "вокзал")
        If ResolvedVokName.IndexOf(bareWord, StringComparison.OrdinalIgnoreCase) >= 0 Then
            Return ResolvedVokName
        End If

        Return If(ResolvedVokType = 2, "аэропорта ", "вокзала ") & ResolvedVokName
    End Function

    ''' <summary>
    ''' Канонический путь текущей страницы: /{city2}/{city_id}/street/{street_url}/{street_id}
    ''' для улицы, /{city2}/{city_id}/vokzal/{vok2}/{vok_id} для вокзала,
    ''' /{city2}/{city_id}/aeroport/{vok2}/{vok_id} для аэропорта (см. VokUrlSegment) или
    ''' /{city2}/{city_id}/metro/{slug}/{metro_id} для станции метро (slug — на лету через
    ''' Slugify, у metro нет своей колонки-слага, см. ResolvedMetroName), либо просто
    ''' /{city2}/{city_id}, если ни один из Resolved*Id не задан (лендинг на весь город).
    ''' Используется и для 301-редиректа при несовпадении city2/frend_url/s_city, и
    ''' для всех ссылок на странице (BuildUrl, форма фильтров) — те раньше строились как
    ''' относительный "Landing.aspx?...", что ломалось на текущем pretty-URL (браузер резолвил
    ''' его как .../street/{street_url}/Landing.aspx?... вместо реального маршрута, 404).
    ''' </summary>
    ''' <summary>
    ''' Предел, на котором две одноимённые станции метро в одном городе считаются одной и
    ''' той же, — 400 метров. Записи одной станции в справочнике стоят в нескольких
    ''' десятках метров друг от друга, а «Смоленская» в Москве — это две разные станции в
    ''' полутора километрах, у них и окрестности, и гостиницы вокруг разные, сводить их
    ''' в одну страницу нельзя. У ресторанов и заводов предела нет: там одно название в
    ''' городе и правда означает одно место (см. HotelsDb.GetCanonicalPlace).
    ''' </summary>
    Private Const MetroCanonicalMaxMeters As Double = 400.0

    ''' <summary>
    ''' «Главная» запись среди одноимённых в этом городе — на неё ведёт rel=canonical
    ''' (HotelsDb.GetCanonicalPlace). Nothing — спрашивать нечего или база не ответила.
    '''
    ''' Считается один раз за запрос: это отдельный запрос к базе, а зовут его из разметки.
    ''' Разделов три (рестораны, заводы, метро), но на странице разобран всегда ровно один,
    ''' так что поле одно.
    ''' </summary>
    Private _canonicalPlace As HotelsDb.CanonicalPlace = Nothing
    Private _canonicalPlaceAsked As Boolean = False

    Private Function CanonicalPlaceRecord() As HotelsDb.CanonicalPlace
        If _canonicalPlaceAsked Then
            Return _canonicalPlace
        End If

        _canonicalPlaceAsked = True

        If ResolvedCityId > 0 Then
            If ResolvedRestaurantId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedRestaurantName) Then
                _canonicalPlace = HotelsDb.GetCanonicalPlace("restaurant", ResolvedCityId,
                                                             ResolvedRestaurantName, 0, 0, 0)
            ElseIf ResolvedFactoryId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedFactoryName) Then
                _canonicalPlace = HotelsDb.GetCanonicalPlace("factories", ResolvedCityId,
                                                             ResolvedFactoryName, 0, 0, 0)
            ElseIf ResolvedMetroId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMetroName) Then
                ' Точка станции — координаты самой страницы: лендинг метро строится вокруг
                ' них (см. ResolvedLat/ResolvedLng в Page_Load).
                _canonicalPlace = HotelsDb.GetCanonicalPlace("metro", ResolvedCityId,
                                                             ResolvedMetroName, ResolvedLat, ResolvedLng,
                                                             MetroCanonicalMaxMeters)
            End If
        End If

        Return _canonicalPlace
    End Function

    ''' <summary>
    ''' Адрес для &lt;link rel="canonical"&gt; — отдельно от CanonicalPath, и это важно.
    '''
    ''' CanonicalPath делает на сайте ещё две работы: по нему страница делает 301 при
    ''' несовпадении city2/frend_url/s_city и по нему же собраны ВСЕ ссылки и форма
    ''' фильтров на самой странице. Подмени его у дубликата — страница начала бы
    ''' перенаправлять сама себя на чужой адрес, а фильтры уводили бы на другую запись.
    ''' Поэтому подмена живёт здесь, и её видит только тег canonical.
    '''
    ''' Подмена одна и та же у трёх разделов — ресторанов, заводов и метро: если в городе
    ''' есть одноимённые записи, canonical ведёт на ту, у которой id больше, так просил
    ''' владелец. У метро добавлен предел по расстоянию (MetroCanonicalMaxMeters), иначе
    ''' две разные станции с одним названием слились бы в одну страницу.
    '''
    ''' Слаг берётся у САМОЙ канонической записи (metro.metro2), а не у текущей: иначе
    ''' canonical указывал бы на адрес, который страница тут же исправляет 301-м редиректом.
    ''' У ресторанов и заводов слаг в адресе один на раздел, и колонки для него нет —
    ''' подставляется постоянная строка.
    '''
    ''' Дубликатов нет (вернулась своя же запись), название или город не разобраны, база не
    ''' ответила — canonical остаётся прежним, адресом самой страницы.
    ''' </summary>
    ''' <summary>
    ''' Текст для og:- и twitter:-тегов.
    '''
    ''' Заголовок и описание на странице выводятся БЕЗ экранирования (так было всегда), и в
    ''' описании лежат готовые HTML-мнемоники — эмодзи вида &amp;#128205;. Если подставить их в
    ''' content как есть, а потом экранировать, амперсанд удвоится и в превью попадёт
    ''' «&amp;#128205;» вместо эмодзи. Поэтому сначала раскрываем мнемоники, затем экранируем
    ''' один раз — здесь это делает H() в разметке.
    ''' </summary>
    Protected Function TextForSocial(value As String) As String
        If String.IsNullOrEmpty(value) Then
            Return ""
        End If

        Return HttpUtility.HtmlDecode(value).Trim()
    End Function

    ''' <summary>
    ''' Картинка для превью ссылки (og:image, twitter:image).
    '''
    ''' Сначала фото города: файлы лежат в /images/cities и названы по city_id, расширения
    ''' встречаются разные (jpg и png), поэтому проверяются оба. Фото привязано к городу, а
    ''' не к странице: у лендинга улицы, метро или ТЦ своего изображения нет, а город у них
    ''' один и тот же. Нет фото — общая картинка сайта, она же уходит на главную и служебные
    ''' страницы: пустой og:image Facebook трактует как «картинки нет» и показывает голую
    ''' ссылку, а это ровно то, от чего уходим.
    ''' </summary>
    Protected Function SocialImageUrl() As String
        Const SiteRoot As String = "https://www.hotel24.ru"
        ' 31.12.2026: у улицы своё превью лучше городского: берём фото ближайшего
        ' отеля, который реально стоит на этой улице (StreetMatchedHotels отсортирован
        ' по расстоянию). Нет фото/street_id — ниже прежний путь: фото города/сайта.
        If ResolvedStreetId > 0 AndAlso StreetMatchedHotels IsNot Nothing Then
            For Each matchedHotel As YandexHotel In StreetMatchedHotels
                Dim imageUrl As String = If(matchedHotel.ImageUrl, "").Trim()
                If imageUrl.Length = 0 Then Continue For
                If imageUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) OrElse
                   imageUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) Then Return imageUrl
                If imageUrl.StartsWith("//", StringComparison.Ordinal) Then Return "https:" & imageUrl
                Return SiteRoot & If(imageUrl.StartsWith("/", StringComparison.Ordinal), "", "/") & imageUrl
            Next
        End If

        ' 31.12.2026: у городской страницы тоже не общий городской файл: берём фото
        ' первого отеля выдачи с картинкой. Это реальный объект текущего города,
        ' а если фото нет — прежний городской/сайтовый fallback ниже.
        If IsPlainCityLanding() AndAlso MailPageItems IsNot Nothing Then
            For Each listingHotel As BigDataHotel In MailPageItems
                Dim cityHotelImage As String = If(listingHotel.ImageUrl, "").Trim()
                If cityHotelImage.Length = 0 Then Continue For
                If cityHotelImage.StartsWith("https://", StringComparison.OrdinalIgnoreCase) OrElse
                   cityHotelImage.StartsWith("http://", StringComparison.OrdinalIgnoreCase) Then Return cityHotelImage
                If cityHotelImage.StartsWith("//", StringComparison.Ordinal) Then Return "https:" & cityHotelImage
                Return SiteRoot & If(cityHotelImage.StartsWith("/", StringComparison.Ordinal), "", "/") & cityHotelImage
            Next
        End If
        If ResolvedCityId > 0 Then
            Dim cityId As String = ResolvedCityId.ToString(CultureInfo.InvariantCulture)

            For Each extension As String In {"jpg", "png"}
                Dim relative As String = "/images/cities/" & cityId & "." & extension

                If IO.File.Exists(Server.MapPath("~" & relative)) Then
                    Return SiteRoot & relative
                End If
            Next
        End If

        Return SiteRoot & "/og-hotel24.png"
    End Function

    ''' <summary>Параметр страницы для canonical/og:url: первая страница остаётся без query, остальные — self-canonical.</summary>
    Private Function CanonicalPageQuerySuffix() As String
        If CurrentPageNumber > 1 Then
            Return "?page=" & CurrentPageNumber.ToString(CultureInfo.InvariantCulture)
        End If
        Return ""
    End Function

    Private Function WithCanonicalPage(path As String) As String
        Return path & CanonicalPageQuerySuffix()
    End Function

    Protected Function CanonicalLinkPath() As String
        Dim canonical As HotelsDb.CanonicalPlace = CanonicalPlaceRecord()

        If canonical IsNot Nothing AndAlso canonical.PlaceId > 0 Then
            Dim basePath As String = "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId

            If ResolvedRestaurantId > 0 AndAlso canonical.PlaceId <> ResolvedRestaurantId Then
                Return WithCanonicalPage(basePath & "/restaurants/" & RestaurantUrlSlug & "/" &
                                       canonical.PlaceId.ToString(CultureInfo.InvariantCulture))
            End If

            If ResolvedFactoryId > 0 AndAlso canonical.PlaceId <> ResolvedFactoryId Then
                Return WithCanonicalPage(basePath & "/factories/" & FactoryUrlSlug & "/" &
                                       canonical.PlaceId.ToString(CultureInfo.InvariantCulture))
            End If

            If ResolvedMetroId > 0 AndAlso canonical.PlaceId <> ResolvedMetroId Then
                Dim canonicalSlug As String = If(Not String.IsNullOrEmpty(canonical.PlaceSlug),
                                                 canonical.PlaceSlug, HotelsFormat.Slugify(ResolvedMetroName))

                Return WithCanonicalPage(basePath & "/metro/" & HttpUtility.UrlPathEncode(canonicalSlug) & "/" &
                                       canonical.PlaceId.ToString(CultureInfo.InvariantCulture))
            End If
        End If

        Return WithCanonicalPage(CanonicalPath())
    End Function
    Protected Function CanonicalPath() As String
        Dim basePath As String = "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId
        If ResolvedVokId > 0 Then
            Return basePath & "/" & VokUrlSegment() & "/" & HotelsFormat.UrlSlug(ResolvedVokUrlSlug) & "/" & ResolvedVokId
        End If
        If ResolvedStreetId > 0 Then
            Return basePath & "/street/" & HotelsFormat.UrlSlug(ResolvedStreetUrl) & "/" & ResolvedStreetId
        End If
        If ResolvedMuseumId > 0 Then
            Return basePath & "/museums/" & MuseumUrlSlug & "/" & ResolvedMuseumId
        End If
        If ResolvedHospitalId > 0 Then
            Return basePath & "/city-clinical-hospitals/" & HospitalUrlSlug & "/" & ResolvedHospitalId
        End If
        If ResolvedMallId > 0 Then
            Return basePath & "/malls/" & MallUrlSlug & "/" & ResolvedMallId
        End If
        If ResolvedHallId > 0 Then
            Return basePath & "/concert-halls/" & HallUrlSlug & "/" & ResolvedHallId
        End If
        If ResolvedAgencyId > 0 Then
            Return basePath & "/government-agencies/" & AgencyUrlSlug & "/" & ResolvedAgencyId
        End If
        If ResolvedEduId > 0 Then
            Return basePath & "/edu/" & EduUrlSlug & "/" & ResolvedEduId
        End If
        If ResolvedStationId > 0 Then
            Return basePath & "/bus-stations/" & StationUrlSlug & "/" & ResolvedStationId
        End If
        If ResolvedVoenkomatId > 0 Then
            Return basePath & "/mil/" & VoenkomatUrlSlug & "/" & ResolvedVoenkomatId
        End If
        If ResolvedComplexId > 0 Then
            Return basePath & "/residential-complex/" & ComplexUrlSlug & "/" & ResolvedComplexId
        End If
        If ResolvedBathhouseId > 0 Then
            Return basePath & "/bathhouses/" & BathhouseUrlSlug & "/" & ResolvedBathhouseId
        End If
        If ResolvedRestaurantId > 0 Then
            Return basePath & "/restaurants/" & RestaurantUrlSlug & "/" & ResolvedRestaurantId
        End If
        If ResolvedChurchId > 0 Then
            Return basePath & "/churches/" & ChurchUrlSlug & "/" & ResolvedChurchId
        End If
        If ResolvedZagsId > 0 Then
            Return basePath & "/zags/" & ZagsUrlSlug & "/" & ResolvedZagsId
        End If
        If ResolvedExpoId > 0 Then
            ' Слаг из expocenter.expocenter_translit — то же, что у пляжей и районов, включая
            ' заглушку UrlSlug("") на случай незаполненной колонки.
            Return basePath & "/expo/" & HotelsFormat.UrlSlug(ResolvedExpoUrlSlug) & "/" & ResolvedExpoId
        End If
        If ResolvedStadiumId > 0 Then
            ' Слаг из stadiums.stadium2 — то же самое.
            Return basePath & "/stadiums/" & HotelsFormat.UrlSlug(ResolvedStadiumUrlSlug) & "/" & ResolvedStadiumId
        End If
        If ResolvedTheaterId > 0 Then
            Return basePath & "/theaters/" & TheaterUrlSlug & "/" & ResolvedTheaterId
        End If
        If ResolvedNightClubId > 0 Then
            ' Слаг из nightclubs.nightclub2 — то же, что у стадионов, включая заглушку
            ' UrlSlug("") на случай незаполненной колонки.
            Return basePath & "/night-clubs/" & HotelsFormat.UrlSlug(ResolvedNightClubUrlSlug) & "/" & ResolvedNightClubId
        End If
        If ResolvedZooId > 0 Then
            Return basePath & "/zoo/" & ZooUrlSlug & "/" & ResolvedZooId
        End If
        If ResolvedFsinId > 0 Then
            Return basePath & "/fsin/" & FsinUrlSlug & "/" & ResolvedFsinId
        End If
        If ResolvedFactoryId > 0 Then
            Return basePath & "/factories/" & FactoryUrlSlug & "/" & ResolvedFactoryId
        End If
        If ResolvedMfcId > 0 Then
            Return basePath & "/mfc/" & MfcUrlSlug & "/" & ResolvedMfcId
        End If
        If ResolvedMosqueId > 0 Then
            Return basePath & "/mosques/" & MosqueUrlSlug & "/" & ResolvedMosqueId
        End If
        If ResolvedParkId > 0 Then
            Return basePath & "/parks/" & ParkUrlSlug & "/" & ResolvedParkId
        End If
        If ResolvedAquaParkId > 0 Then
            Return basePath & "/aqua-parks/" & AquaParkUrlSlug & "/" & ResolvedAquaParkId
        End If
        If ResolvedEmbassyId > 0 Then
            ' Слаг из embassy.embassy2 — то же самое. Сегмент пути в единственном числе
            ' (/embassy), как и имя таблицы, — так его знает каталог и старые ссылки.
            Return basePath & "/embassy/" & HotelsFormat.UrlSlug(ResolvedEmbassyUrlSlug) & "/" & ResolvedEmbassyId
        End If
        If ResolvedVetkaId > 0 Then
            ' Слаг из vetka.vetka2 — своего у страницы нет. Пустой (в справочнике не заполнили)
            ' оставил бы в адресе дырку //, поэтому подставляется заглушка UrlSlug("").
            Return basePath & "/vetki/" & HotelsFormat.UrlSlug(ResolvedVetkaUrlSlug) & "/" & ResolvedVetkaId
        End If
        If ResolvedCourtId > 0 Then
            ' Слаг из law_court2 — своего у страницы нет. Пустой (в справочнике не заполнили)
            ' оставил бы в адресе дырку //, поэтому подставляется заглушка UrlSlug("").
            Return basePath & "/law-court/" & HotelsFormat.UrlSlug(ResolvedCourtUrlSlug) & "/" & ResolvedCourtId
        End If
        If ResolvedBeachId > 0 Then
            ' Слаг из beaches.beach2 — то же, что у судов, включая заглушку на случай
            ' незаполненной колонки.
            Return basePath & "/beaches/" & HotelsFormat.UrlSlug(ResolvedBeachUrlSlug) & "/" & ResolvedBeachId
        End If
        If ResolvedDistrictId > 0 Then
            ' Слаг из area.area2 — то же самое.
            Return basePath & "/area/" & HotelsFormat.UrlSlug(ResolvedDistrictUrlSlug) & "/" & ResolvedDistrictId
        End If
        If ResolvedScienceId > 0 Then
            ' Слаг у всех научных центров в адресе один и тот же — так устроены ссылки из
            ' каталога (ScienceHref в Science.aspx.vb) и так их знает csstest_2.
            Return basePath & "/science/" & ScienceUrlSlug & "/" & ResolvedScienceId
        End If
        If ResolvedMetroId > 0 Then
            ' ResolvedMetroSlug (metro.metro2) — реальный слаг в БД, не Slugify(ResolvedMetroName)
            ' на лету: для станций с уточнением линии в названии эти два способа дают разные
            ' строки (подтверждённый 404 на реальной ссылке из каталога, см. Metro.aspx.vb.MetroHref).
            Dim metroSlug As String = If(Not String.IsNullOrEmpty(ResolvedMetroSlug), ResolvedMetroSlug, HotelsFormat.Slugify(ResolvedMetroName))
            Return basePath & "/metro/" & HttpUtility.UrlPathEncode(metroSlug) & "/" & ResolvedMetroId
        End If
        Return basePath
    End Function

    ' Строка запроса для канонического редиректа: все исходные параметры, кроме тех,
    ' что уже закодированы в самом пути (city2/s_city/geo/frend_url и id объекта).
    '
    ' Id объекта исключается не для красоты адреса. Правила перезаписи подставляют его в
    ' строку запроса сами и при этом стоят с appendQueryString="true": оставленный здесь
    ' zags_id=5 после редиректа пришёл бы вторым таким же параметром, Request.QueryString
    ' склеил бы их в "5,5", Integer.TryParse на этом падает — и страница, до которой
    ' редирект вёл, отвечала бы "Некорректный параметр". Ровно тот случай, ради которого
    ' слаг в шаблонах правил оставлен свободным сегментом: старая ссылка с другим слагом.
    Private Function BuildRedirectQueryString() As String
        Dim excludedKeys As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "city2", "s_city", "geo", "frend_url",
            "street_id", "vok_id", "metro_id", "science_id", "museum_id", "hospital_id",
            "mall_id", "hall_id", "agency_id", "edu_id", "station_id", "voenkomat_id",
            "complex_id", "bathhouse_id", "court_id", "restaurant_id", "church_id",
            "zags_id", "vetka_id", "beach_id", "area_id", "expo_id", "stadium_id", "theater_id",
            "nightclub_id", "embassy_id", "zoo_id", "aquapark_id",
            "fsin_id", "factory_id", "mfc_id", "mosque_id", "park_id"}
        Dim parts As New List(Of String)()
        For Each key As String In Request.QueryString.AllKeys
            If key Is Nothing OrElse excludedKeys.Contains(key) Then Continue For
            parts.Add(HttpUtility.UrlEncode(key) & "=" & HttpUtility.UrlEncode(Request.QueryString(key)))
        Next
        Return String.Join("&", parts)
    End Function

    Protected Function BuildUrl(overrideValues As Dictionary(Of String, String)) As String
        Dim parts As New List(Of String)()
        For Each key As String In StateKeys
            Dim value As String = Nothing
            If overrideValues IsNot Nothing AndAlso overrideValues.ContainsKey(key) Then
                value = overrideValues(key)
            Else
                value = Q(key)
            End If
            If Not String.IsNullOrEmpty(value) Then
                parts.Add(key & "=" & HttpUtility.UrlEncode(value))
            End If
        Next

        ' stars/ytype/amenities — множественные параметры (несколько чекбоксов с одним name),
        ' обычный Q()/StateKeys с ними не справится (там один ключ = одно значение).
        Dim clearStars As Boolean = overrideValues IsNot Nothing AndAlso
            overrideValues.ContainsKey("stars") AndAlso String.IsNullOrEmpty(overrideValues("stars"))
        If Not clearStars Then
            For Each s As String In ReadSelectedStars()
                parts.Add("stars=" & HttpUtility.UrlEncode(s))
            Next
        End If

        Dim clearTypes As Boolean = overrideValues IsNot Nothing AndAlso
            overrideValues.ContainsKey("ytype") AndAlso String.IsNullOrEmpty(overrideValues("ytype"))
        If Not clearTypes Then
            For Each t As String In ReadSelectedTypes()
                parts.Add("ytype=" & HttpUtility.UrlEncode(t))
            Next
        End If

        Dim clearAmenities As Boolean = overrideValues IsNot Nothing AndAlso
            overrideValues.ContainsKey("amenities") AndAlso String.IsNullOrEmpty(overrideValues("amenities"))
        If Not clearAmenities Then
            For Each a As String In ReadSelectedAmenities()
                parts.Add("amenities=" & HttpUtility.UrlEncode(a))
            Next
        End If

        If parts.Count = 0 Then
            Return CanonicalPath()
        End If
        Return CanonicalPath() & "?" & String.Join("&", parts)
    End Function

    Protected Function PageUrl(pageNumber As Integer) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"page", pageNumber.ToString()}, {"sort", CurrentSortKey()}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function RenderPageNumbers() As String
        Const windowSize As Integer = 7
        Dim firstPage As Integer = Math.Max(1, CurrentPageNumber - windowSize \ 2)
        Dim lastPage As Integer = Math.Min(TotalPagesCount, firstPage + windowSize - 1)
        firstPage = Math.Max(1, lastPage - windowSize + 1)

        Dim html As New System.Text.StringBuilder()
        For pageNum As Integer = firstPage To lastPage
            If pageNum = CurrentPageNumber Then
                html.Append("<span class=""page-btn page-num active"" aria-current=""page"">" &
                            pageNum.ToString() & "</span>")
            Else
                html.Append("<a class=""page-btn page-num"" aria-label=""Страница " & pageNum.ToString() &
                            """ href=""" & H(PageUrl(pageNum)) & """>" & pageNum.ToString() & "</a>")
            End If
        Next
        Return html.ToString()
    End Function

    ''' <summary>
    ''' Ссылка на конкретный вариант сортировки — без переключения/тоггла, значение всегда
    ''' то, что передали (используется в едином select'е сортировки: дешевле/дороже/ближе/дальше).
    ''' </summary>
    Protected Function SortOptionUrl(sortKey As String) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"sort", sortKey}, {"page", ""}}
        Return BuildUrl(overrideValues)
    End Function

    ''' <summary>
    ''' Выбранная сортировка выдачи. Пусто в адресе — умолчание, и оно разное.
    '''
    ''' Страница города: цена по возрастанию — решение владельца 21.12.2026. Раньше здесь было
    ''' «Вперемешку» (случайный порядок от зерна суток, см. RandomSortSeed), ещё раньше —
    ''' по возрастанию цены. Своей точки у городской страницы нет — центр условен, и
    ''' расстояние до него человеку мало что говорит; цена говорит сразу. Гостиницы без цены
    ''' при этом уходят в конец, а не в начало (ISNULL(price, 999999999) в процедуре).
    '''
    ''' Лендинг точки — метро, улица, вокзал, ЗАГС: по расстоянию, как было. Там расстояние и
    ''' есть обещание страницы: человек пришёл за гостиницей рядом с этой точкой, и ставить
    ''' первой дешёвую в трёх километрах значит обмануть его же ожидание.
    '''
    ''' Умолчание задаётся здесь одним местом — его читают и выдача (BindResults), и живая
    ''' ветка Яндекса, и подсветка активной кнопки сортировки в разметке.
    ''' </summary>
    Protected Function CurrentSortKey() As String
        If Not String.IsNullOrEmpty(Q("sort")) Then
            Return Q("sort")
        End If

        ' ?action=online — выдача с сортировкой «цена по возрастанию» на ЛЮБОМ лендинге
        ' (решение владельца 29.12.2026). У городского лендинга это и так умолчание, а у
        ' точечного (улица, метро, вокзал...) по умолчанию было «по расстоянию» — теперь
        ' с action=online оно тоже «Дешевле». Явно указанный sort= в адресе уважаем —
        ' он стоит выше этой проверки.
        If IsOnlineActionRequest() Then
            Return "price_asc"
        End If

        If IsPlainCityLanding() Then
            ' 31.12.2026: городская выдача по умолчанию — по рейтингу, а не «Дешевле».
            ' Иначе первый экран занимали хостелы за 332–1 600 ₽, а не отели 3–5★.
            ' SQL-процедура уже умеет rating_desc (fix_usp_LandingHotelSearch_rating_sort.sql);
            ' без оценки — в конце. «Дешевле» остаётся явным sort=price_asc.
            Return "rating_desc"
        End If

        Return "distance"
    End Function

    ''' <summary>Подпись текущего варианта сортировки для кнопки "Сортировать: ..." в шапке
    ''' списка (десктоп) — тот же дропдаун-паттерн, что и в Search_yandex.aspx (.sort-dropdown),
    ''' см. CurrentSortLabel/YandexCurrentSortLabel там же.</summary>
    Protected Function CurrentSortLabel() As String
        Select Case CurrentSortKey()
            Case "random" : Return "Вперемешку"
            Case "distance_desc" : Return "Дальше"
            Case "rating_desc" : Return "По рейтингу"
            Case "price_asc" : Return "Дешевле"
            Case "price_desc" : Return "Дороже"
            Case Else : Return "Ближе"
        End Select
    End Function

    Protected Function ResetFiltersUrl() As String
        Dim overrideValues As New Dictionary(Of String, String) From {
            {"pricemin", ""}, {"pricemax", ""}, {"sort", CurrentSortKey()}, {"page", ""},
            {"stars", ""}, {"ytype", ""}, {"amenities", ""}, {"metro", ""}, {"district", ""}, {"beach", ""}
        }
        Return BuildUrl(overrideValues)
    End Function

    ''' <summary>Название выбранной станции метро для кнопок-открывашек модалки (сайдбар и
    ''' .hotel-list-header, см. Landing.aspx) — сам URL хранит id (Q("metro")), название для
    ''' человека резолвится здесь через SelectedMetroStation (см. Page_Load).</summary>
    Protected Function SelectedMetroLabel() As String
        Return If(SelectedMetroStation IsNot Nothing, SelectedMetroStation.StationName, "")
    End Function

    ''' <summary>То же самое, что SelectedMetroLabel, но для выбранного района.</summary>
    Protected Function SelectedDistrictLabel() As String
        Return If(SelectedDistrict IsNot Nothing, SelectedDistrict.AreaName, "")
    End Function

    ''' <summary>
    ''' Название района в справочнике иногда уже содержит слово-тип: «Приморский район»,
    ''' «Микрорайон им. Бумагина», «Планировочный район Ново-Александровск», «7-й микрорайон».
    ''' Нельзя слепо ставить перед таким названием ещё одно «в районе» — получалась
    ''' тавтология «в районе Приморский район». Возвращаем имя в именительном с одним
    ''' словом-типом: «район Приморский», «микрорайон им. Бумагина», «7-й микрорайон».
    ''' </summary>
    Private Function DistrictNominativeText(value As String) As String
        Dim text As String = Regex.Replace(If(value, "").Trim(), "\s+", " ")
        If text.Length = 0 Then Return ""

        Dim numbered As Match = Regex.Match(text, "^(\d+)-й\s+микрорайон$", RegexOptions.IgnoreCase)
        If numbered.Success Then Return numbered.Groups(1).Value & "-й микрорайон"

        If Regex.IsMatch(text, "^микрорайон\s+", RegexOptions.IgnoreCase) Then
            Return "микрорайон " & text.Substring("микрорайон ".Length).Trim()
        End If

        text = Regex.Replace(text, "^планировочный\s+район\s+", "", RegexOptions.IgnoreCase)
        text = Regex.Replace(text, "^район\s+", "", RegexOptions.IgnoreCase)
        text = Regex.Replace(text, "\s+район$", "", RegexOptions.IgnoreCase)
        If text.Length = 0 Then Return value.Trim()
        Return "район " & text
    End Function

    ''' <summary>«в районе Приморский» / «в микрорайоне им. Бумагина» / «в 7-м микрорайоне».</summary>
    Private Function DistrictWhereText(value As String) As String
        Dim nominative As String = DistrictNominativeText(value)
        If nominative.Length = 0 Then Return ""

        Dim numbered As Match = Regex.Match(nominative, "^(\d+)-й микрорайон$", RegexOptions.IgnoreCase)
        If numbered.Success Then Return "в " & numbered.Groups(1).Value & "-м микрорайоне"

        If nominative.StartsWith("микрорайон ", StringComparison.OrdinalIgnoreCase) Then
            Return "в микрорайоне " & nominative.Substring("микрорайон ".Length)
        End If
        If nominative.StartsWith("район ", StringComparison.OrdinalIgnoreCase) Then
            Return "в районе " & nominative.Substring("район ".Length)
        End If
        Return nominative
    End Function

    ''' <summary>«района Приморский» / «микрорайона им. Бумагина» / «7-го микрорайона».</summary>
    Private Function DistrictGenitiveText(value As String) As String
        Dim nominative As String = DistrictNominativeText(value)
        If nominative.Length = 0 Then Return ""

        Dim numbered As Match = Regex.Match(nominative, "^(\d+)-й микрорайон$", RegexOptions.IgnoreCase)
        If numbered.Success Then Return numbered.Groups(1).Value & "-го микрорайона"

        If nominative.StartsWith("микрорайон ", StringComparison.OrdinalIgnoreCase) Then
            Return "микрорайона " & nominative.Substring("микрорайон ".Length)
        End If
        If nominative.StartsWith("район ", StringComparison.OrdinalIgnoreCase) Then
            Return "района " & nominative.Substring("район ".Length)
        End If
        Return nominative
    End Function

    ''' <summary>То же самое, что SelectedMetroLabel, но для выбранного пляжа.</summary>
    Protected Function SelectedBeachLabel() As String
        Return If(SelectedBeach IsNot Nothing, SelectedBeach.BeachName, "")
    End Function

    ''' <summary>
    ''' Выбранное в фильтре место одной подписью — "метро Комсомольская", "район
    ''' Даниловский", "пляж Ривьера". "" — если ничего не выбрано.
    '''
    ''' Порядок тот же, что и везде (пляж → район → метро, см. TryGetReferencePoint):
    ''' в адресе их может оказаться несколько сразу, и побеждать должен один и тот же.
    ''' </summary>
    Protected Function SelectedPlaceLabel() As String
        If SelectedBeach IsNot Nothing Then
            Return "пляж " & SelectedBeach.BeachName
        End If
        If SelectedDistrict IsNot Nothing Then
            Return DistrictNominativeText(SelectedDistrict.AreaName)
        End If
        If SelectedMetroStation IsNot Nothing Then
            Return "метро " & SelectedMetroStation.StationName
        End If
        Return ""
    End Function

    ''' <summary>Первая по порядку (метро → районы → пляжи) доступная вкладка модалки
    ''' #locationModal — для начального текста заголовка и того, какая панель не скрыта в
    ''' разметке по умолчанию (JS переключает по-настоящему при каждом открытии модалки, см.
    ''' switchLocationTab в landing.js — здесь только чтобы не мелькало неверное состояние на
    ''' долю секунды до срабатывания JS). "" — если у города нет ни одной из этих точек вообще
    ''' (тогда сам #locationModal не рендерится, см. Landing.aspx).</summary>
    Protected Function DefaultLocationTab() As String
        If AvailableMetroStations.Count > 0 Then Return "metro"
        If AvailableDistricts.Count > 0 Then Return "district"
        If AvailableBeaches.Count > 0 Then Return "beach"
        Return ""
    End Function

    Protected Function DefaultLocationTabLabel() As String
        Select Case DefaultLocationTab()
            Case "metro" : Return "Метро"
            Case "district" : Return "Районы"
            Case "beach" : Return "Пляжи"
            Case Else : Return ""
        End Select
    End Function

    ''' <summary>Есть ли смысл показывать сам переключатель вкладок в #locationModal — только
    ''' если у города есть больше одного вида точек (метро+район, метро+пляж, район+пляж, или
    ''' все три) — иначе выбирать не из чего, показывается единственная панель без
    ''' переключателя.</summary>
    Protected Function ShowLocationTabsBar() As Boolean
        Dim count As Integer = 0
        If AvailableMetroStations.Count > 0 Then count += 1
        If AvailableDistricts.Count > 0 Then count += 1
        If AvailableBeaches.Count > 0 Then count += 1
        Return count > 1
    End Function

    ' ---- Чекбоксы фильтров (звёзды/тип/удобства) — множественные GET-параметры ----

    Private Function ReadSelectedStars() As List(Of String)
        Dim values As String() = Request.QueryString.GetValues("stars")
        If values Is Nothing Then
            Return New List(Of String)()
        End If
        Return values.Where(Function(v) Not String.IsNullOrEmpty(v)).ToList()
    End Function

    Protected Function IsStarChecked(starValue As Integer) As String
        Dim values As String() = Request.QueryString.GetValues("stars")
        If values IsNot Nothing AndAlso values.Contains(starValue.ToString()) Then
            Return " checked=""checked"""
        End If
        Return ""
    End Function

    ''' <summary>Количество гостиниц с этой звёздностью — см. AvailableStarCounts
    ''' (fix_usp_LandingHotelSearch_facet_counts.sql). AvailableStars уже содержит только
    ''' значения с ненулевым счётчиком (GROUP BY в самой процедуре) — здесь просто отдаём
    ''' число для подписи, отдельного скрытия при нуле не нужно.</summary>
    Protected Function StarHotelCount(starValue As Integer) As Integer
        Dim count As Integer = 0
        AvailableStarCounts.TryGetValue(starValue, count)
        Return count
    End Function

    Private Function ReadSelectedTypes() As List(Of String)
        Dim values As String() = Request.QueryString.GetValues("ytype")
        If values Is Nothing Then
            Return New List(Of String)()
        End If
        Return values.Where(Function(v) Not String.IsNullOrEmpty(v)).ToList()
    End Function

    Protected Function IsTypeChecked(typeKey As String) As String
        Dim values As String() = Request.QueryString.GetValues("ytype")
        If values IsNot Nothing AndAlso values.Contains(typeKey) Then
            Return " checked=""checked"""
        End If
        Return ""
    End Function

    ''' <summary>Количество гостиниц с этим типом размещения — см. StarHotelCount выше
    ''' (тот же приём, AvailableTypes уже без нулевых значений).</summary>
    Protected Function TypeHotelCount(typeKey As String) As Integer
        Dim count As Integer = 0
        AvailableTypeCounts.TryGetValue(typeKey, count)
        Return count
    End Function

    Private Function ReadSelectedAmenities() As List(Of String)
        Dim values As String() = Request.QueryString.GetValues("amenities")
        If values Is Nothing Then
            Return New List(Of String)()
        End If
        Return values.Where(Function(v) Not String.IsNullOrEmpty(v)).ToList()
    End Function

    Protected Function IsAmenityChecked(amenityKey As String) As String
        Dim values As String() = Request.QueryString.GetValues("amenities")
        If values IsNot Nothing AndAlso values.Contains(amenityKey) Then
            Return " checked=""checked"""
        End If
        Return ""
    End Function

    ''' <summary>
    ''' Список/плитка карточек — cookie "hotelCardView" пишет landing.js при клике
    ''' (setCardView), читаем её здесь, чтобы сразу отрендерить нужный вид на сервере и не
    ''' переключать класс уже после загрузки страницы через JS (вызывало заметный флеш/скачок
    ''' вёрстки, если сохранённый вид отличался от вида по умолчанию).
    '''
    ''' ПО УМОЛЧАНИЮ — СПИСОК, в один столбец: так решил владелец. Поэтому условие
    ''' перевёрнуто и проверяет "grid", а не "list": нет cookie — значит человек вид не
    ''' выбирал, и показываем список. Плитку он получит, только если нажал её сам.
    '''
    ''' То же правило написано вторым концом в landing.js (getSavedCardView). Разойдись
    ''' они — страница приехала бы с сервера одним видом, а скрипт тут же переключил бы её
    ''' на другой, и вёрстка прыгала бы у каждого, кто вида не выбирал.
    '''
    ''' Касается только широких экранов: до 761 пикселя карточки и так в один столбец, а
    ''' самого переключателя там нет (footer.css).
    ''' </summary>
    Protected ReadOnly Property IsListCardView As Boolean
        Get
            Dim cookie As HttpCookie = Request.Cookies("hotelCardView")
            Return cookie Is Nothing OrElse cookie.Value <> "grid"
        End Get
    End Property

    Protected ReadOnly Property UseVerticalMobileCards As Boolean
        Get
            ' Все лендинги, включая Санкт-Петербург, используют горизонтальные мобильные карточки.
            Return False
        End Get
    End Property

    Protected ReadOnly Property AmenityOptions As Dictionary(Of String, String)
        Get
            Return HotelsDb.AmenityLabels
        End Get
    End Property

    Protected ReadOnly Property AmenityGroups As List(Of HotelsDb.AmenityGroup)
        Get
            Return HotelsDb.AmenityGroups
        End Get
    End Property

    ''' <summary>
    ''' Есть ли это удобство хотя бы у одного отеля в текущем радиусе поиска — заполняется
    ''' в BindResults из HotelsDb.SearchLandingHotelsPage (до пустого поиска, при ошибке
    ''' street_id, набор просто останется пустым — тогда ни один чекбокс не покажется).
    ''' </summary>
    Protected Function IsAmenityAvailable(amenityKey As String) As Boolean
        Return AvailableAmenityKeySet.Contains(amenityKey)
    End Function

    ''' <summary>Количество гостиниц с этим удобством — см. AvailableAmenityCounts
    ''' (fix_usp_LandingHotelSearch_facet_counts.sql, база — после звёзд/типа/цены/оценки,
    ''' но БЕЗ фильтра по самим удобствам, чтобы выбор одного не обнулял счётчик остальных).</summary>
    Protected Function AmenityHotelCount(amenityKey As String) As Integer
        Dim count As Integer = 0
        AvailableAmenityCounts.TryGetValue(amenityKey, count)
        Return count
    End Function

    ''' <summary>
    ''' Группу показываем, только если в ней есть хотя бы одно доступное удобство — иначе
    ''' в сайдбаре остался бы пустой заголовок без единого чекбокса под ним.
    ''' </summary>
    Protected Function IsAmenityGroupVisible(amenityGroup As HotelsDb.AmenityGroup) As Boolean
        Return amenityGroup.Keys.Any(Function(k) IsAmenityAvailable(k))
    End Function

    ''' <summary>
    ''' Ключи строки запроса, которыми человек сам сужает выдачу. Нужны для IsNoIndex: ноль
    ''' отелей по выбранному фильтру — это не пустая страница, а пустой результат фильтра.
    ''' sort и page сюда не входят: ни сортировка, ни номер страницы не меняют того, сколько
    ''' отелей нашлось всего.
    ''' </summary>
    Private Shared ReadOnly FilterKeys As String() = {
        "stars", "ytype", "amenities", "pricemin", "pricemax", "radius", "metro", "district", "beach"
    }

    ''' <summary>Выбрал ли человек хоть один фильтр — см. FilterKeys.</summary>
    Private Function HasAnyFilterSelected() As Boolean
        For Each key As String In FilterKeys
            Dim values As String() = Request.QueryString.GetValues(key)
            If values Is Nothing Then Continue For
            If values.Any(Function(v) Not String.IsNullOrEmpty(v)) Then
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>
    ''' Закрывать ли страницу от индексации (meta robots="noindex, follow", см. Landing.aspx).
    ''' Да — когда показывать нечего:
    '''
    '''   * город, улица, вокзал или станция не нашлись в базе (ErrorMessage) — вместо
    '''     страницы стоит сообщение об ошибке;
    '''   * поиск отработал и не нашёл ни одного отеля, причём человек ничего не фильтровал.
    '''
    ''' Условие про фильтры принципиально. Ноль отелей после выбранной звёздности или цены —
    ''' это нормальная работа фильтра, а не пустая страница. Такой адрес и так не попадает в
    ''' индекс отдельно: canonical у него ведёт на чистый путь без строки запроса (см.
    ''' CanonicalPath). А вот noindex на нём уже вреден — сигнал может перетечь по canonical
    ''' на саму страницу, которая с отелями и должна быть в поиске.
    '''
    ''' follow оставляем: ссылки на соседние города и каталоги с такой страницы должны
    ''' обходиться дальше, из выдачи убираем только её саму.
    ''' </summary>
    ''' <summary>
    ''' Поиск отработал, не нашёл ничего, и человек ничего не фильтровал — то есть страница
    ''' пуста сама по себе, а не из-за выбранных звёзд или цены.
    '''
    ''' В этом случае разметка прячет фильтры и сортировку: фильтровать и сортировать нечего,
    ''' а на странице вроде Усть-Карска (в радиусе MaxRadiusKm ни одной гостиницы) совет "измените
    ''' радиус или фильтры" ещё и вводит в заблуждение — радиус уже максимальный, фильтры не
    ''' выбраны. Вместо них показываются ближайшие города с гостиницами и кнопка поиска по
    ''' своему местоположению.
    '''
    ''' Условие ровно то же, что у IsNoIndex (без ветки ошибки): ноль отелей ПОСЛЕ выбранного
    ''' фильтра — обычная работа фильтра, и прятать его тогда нельзя, иначе человек не сможет
    ''' его снять.
    ''' </summary>
    Protected Function IsEmptyUnfilteredResult() As Boolean
        If Not String.IsNullOrEmpty(ErrorMessage) Then
            Return False
        End If

        Return HasSearched AndAlso ResolvedHotelsFoundCount = 0 AndAlso Not HasAnyFilterSelected()
    End Function

    ''' <summary>
    ''' Украинский лендинг (страна по ISO-коду справочника = "UA"). Решение владельца
    ''' 20.12.2026: такие лендинги закрыты от индексации мета-тегом robots noindex, nofollow
    ''' (см. Landing.aspx, ветка IsUkraineLanding).
    ''' </summary>
    Protected Function IsUkraineLanding() As Boolean
        Return String.Equals(HotelsDb.GetCountryIsoCode(ResolvedCountryId), "UA", StringComparison.OrdinalIgnoreCase)
    End Function
    Protected Function IsNoIndex() As Boolean
        If Not String.IsNullOrEmpty(ErrorMessage) Then
            Return True
        End If

        If IsIndexExcludedPlaceType() Then
            Return True
        End If

        Return HasSearched AndAlso ResolvedHotelsFoundCount = 0 AndAlso Not HasAnyFilterSelected()
    End Function

    ''' <summary>
    ''' Типы лендингов, которых в индексе быть не должно: бани, жилые комплексы и далее по
    ''' списку.
    '''
    ''' РЕСТОРАНОВ и ЗАВОДОВ здесь больше нет — убрал по просьбе владельца. Раньше они
    ''' закрывались вместе с остальными, на тех же основаниях (см. ниже). С тех пор оба
    ''' раздела перестали быть тупиками: карточки их лендингов ведут на наши страницы
    ''' гостиниц (HotelsDb.OwnHotelPageOnPlaceLandingsOn), а страницы гостиниц ведут
    ''' обратно — блоками «Кафе и рестораны рядом» и «Заводы и предприятия рядом»
    ''' (HotelPage.NearbyRestaurantsList/NearbyFactoriesList). Закрытый от индексации
    ''' раздел в такой связке работал бы вполсилы.
    '''
    ''' Раньше они закрывались строками Disallow в robots.txt — и это не работало. robots.txt
    ''' запрещает СКАНИРОВАНИЕ, а не индексацию: если на страницу есть ссылки, Google берёт её
    ''' в индекс вслепую, без описания, и выкинуть её оттуда уже нечем — краулер на страницу не
    ''' заходит и никакого запрета не видит. В отчёте индексирования такие адреса лежат
    ''' отдельной строкой "Проиндексировано, несмотря на блокировку в файле robots.txt", у нас
    ''' их 1 218.
    '''
    ''' Поэтому наоборот: сканирование разрешаем (строки из robots.txt убраны), а на самой
    ''' странице отдаём noindex — его краулер прочитает и адрес из индекса уберёт. follow
    ''' оставляем: ссылки с этих страниц на город и каталог обходить по-прежнему можно.
    '''
    ''' Выбор типов не произвольный: это ровно те, что уже стояли в robots.txt, плюс данные
    ''' выгрузки GA за 09.09-06.10 их подтверждали — у ресторанов было 1,6 просмотра на
    ''' страницу и 13 секунд вовлечения, у бань 1,7 и 19 секунд, у жилых комплексов 2,5 и 47
    ''' секунд. Цифры ресторанов снимались тогда, когда с их лендингов некуда было идти;
    ''' после взаимной перелинковки с /hotel/ их стоит пересмотреть заново.
    '''
    ''' Остальные восемь закрытых типов (fsin, factories, mfc, mosques, parks, kat, hotel-for,
    ''' ski-resorts) живут не здесь, а на csstest4.aspx — тег прописан прямо в её разметке.
    ''' </summary>
    Private Function IsIndexExcludedPlaceType() As Boolean
        Return ResolvedBathhouseId > 0 OrElse ResolvedComplexId > 0 OrElse
               ResolvedFsinId > 0 OrElse ResolvedMfcId > 0 OrElse ResolvedMosqueId > 0 OrElse ResolvedParkId > 0
    End Function

    ' ---- Поиск и привязка данных (bigdata.dbo.Hotels) ----

    Private Sub BindResults(lat As Double, lng As Double, radius As Double, pageNumber As Integer)
        ' Результаты могли пересобраться (второй радиус метро/ТЦ) — маршрутную
        ' зону для title/description потом посчитаем заново по новому списку.
        _driveTimeInfo = Nothing
        _driveTimeChecked = False

        Dim starsCsv As String = String.Join(",", ReadSelectedStars())
        Dim typesCsv As String = String.Join(",", ReadSelectedTypes())
        Dim amenitiesCsv As String = String.Join(",", ReadSelectedAmenities())

        Dim priceMinValue As Double
        Dim priceMin As Double? = If(HotelsDb.TryParseInvariant(Q("pricemin"), priceMinValue), priceMinValue, CType(Nothing, Double?))

        Dim priceMaxValue As Double
        Dim priceMax As Double? = If(HotelsDb.TryParseInvariant(Q("pricemax"), priceMaxValue), priceMaxValue, CType(Nothing, Double?))

        Dim sortBy As String = CurrentSortKey()

        ' Весь поиск — шаговый радиус (bbox + country_code), удобства, доступные звёзды/типы,
        ' фильтры, сортировка и пагинация — одним вызовом usp_LandingHotelSearch (один round-trip
        ' к БД вместо street-lookup + N запросов по радиусу + отдельного запроса фото).
        ' У стран, которые ведём через Островок, вместо процедуры вызывается фид — см.
        ' RunLandingSearch, дальше по коду разницы нет.
        Dim searchResult As LandingSearchResult = RunLandingSearchCached(
            lat, lng, radius, starsCsv, typesCsv, amenitiesCsv, priceMin, priceMax, sortBy, pageNumber)

        AvailableStars = searchResult.AvailableStars
        AvailableTypes = searchResult.AvailableTypes
        AvailableStarCounts = searchResult.AvailableStarCounts
        AvailableTypeCounts = searchResult.AvailableTypeCounts
        AvailableAmenityKeySet = New HashSet(Of String)(searchResult.AvailableAmenityKeys, StringComparer.OrdinalIgnoreCase)
        AvailableAmenityCounts = searchResult.AvailableAmenityCounts
        SqlElapsedMs += searchResult.ElapsedMs

        Dim totalCount As Integer = searchResult.TotalCount
        Dim totalPages As Integer = Math.Max(1, CInt(Math.Ceiling(totalCount / CDbl(PageSize))))

        ResolvedHotelsFoundCount = totalCount
        ResolvedEffectiveRadiusKm = searchResult.EffectiveRadiusKm

        Dim clampedPageNumber As Integer = pageNumber
        If clampedPageNumber > totalPages Then
            clampedPageNumber = totalPages
        End If
        If clampedPageNumber < 1 Then
            clampedPageNumber = 1
        End If

        Dim pageItems As List(Of BigDataHotel) = searchResult.PageItems

        ' Запрошенная страница оказалась за пределами реального числа страниц (например, ручное
        ' изменение ?page= в адресе) — SQL уже отдал для неё пустую страницу, перезапрашиваем
        ' с исправленным номером. Редкий случай, не бьёт по обычному пути в один round-trip.
        If clampedPageNumber <> pageNumber Then
            searchResult = RunLandingSearchCached(
                lat, lng, radius, starsCsv, typesCsv, amenitiesCsv, priceMin, priceMax, sortBy, clampedPageNumber)
            pageItems = searchResult.PageItems
            SqlElapsedMs += searchResult.ElapsedMs
        End If

        ' Цены в карточках — живые, с запроса к Островку; в фиде цена одна и без дат.
        ' Всё, что ниже (минимальная цена для текста страницы, разметка), считается уже по ним.
        ApplyOstrovokLivePrices(pageItems, lat, lng)

        ' Блок «Гостиницы на этой улице» — только на улично лендинге. Берём отели
        ' напрямую из bigdata.dbo.Hotels по street_id = ResolvedStreetId (индекс
        ' IX_Hotels_street_id): лёгкий точечный запрос вместо повторного вызова
        ' тяжёлого usp_LandingHotelSearch на всю выдачу. Блок одинаков на всех страницах.
        ' В живой ветке список перезапишет BindYandexFilteredResults тем же способом.
        If ResolvedStreetId > 0 AndAlso Not ShouldUseLiveYandexSearch() Then
            Dim matchedStreetIdSet As HashSet(Of String) = LoadStreetMatchedHotels(lat, lng)

            ' Эти отели уже в блоке над списком — из основного списка их убираем.
            If matchedStreetIdSet.Count > 0 Then
                pageItems = pageItems.Where(Function(h) Not matchedStreetIdSet.Contains(h.HotelId)).ToList()
            End If
        End If
        ' Пересчёта валют здесь нет и внешних курсов мы не спрашиваем: выдача отобрана по
        ' родной валюте страны (см. RunLandingSearch), и все цены на странице уже в ней.

        ' Минимум для title/meta — по ВСЕЙ отфильтрованной выборке (min_price в result set 3).
        ' Раньше он брался из pageItems, то есть с текущей страницы: на сортировке «Ближе»
        ' дешёвый отель со второй страницы не попадал в «цены от», и описание врало.
        If searchResult.MinPrice.HasValue Then
            ResolvedMinPriceFound = searchResult.MinPrice
        End If
        ResolvedMinPrice3KmFound = searchResult.MinPrice3Km

        ResolvedAverageRating = searchResult.AverageRating
        ResolvedCheapestHotelType = searchResult.CheapestHotelType
        ResolvedCheapestHotelName = searchResult.CheapestHotelName
        ResolvedNearestHotelType = searchResult.NearestHotelType
        ResolvedNearestHotelName = searchResult.NearestHotelName
        ResolvedNearestDistanceKm = searchResult.NearestDistanceKm
        ResolvedNearestLatitude = searchResult.NearestLatitude
        ResolvedNearestLongitude = searchResult.NearestLongitude
        ResolvedNearestPriceFound = searchResult.NearestPrice
        Dim pagePrices As List(Of Decimal) = pageItems.Where(Function(h) h.Price.HasValue).Select(Function(h) h.Price.Value).ToList()
        If pagePrices.Count > 0 Then
            If Not ResolvedMinPriceFound.HasValue Then ResolvedMinPriceFound = pagePrices.Min()

            ' Медиана — для блока фактов (см. GeoFacts). Она по-прежнему по ценам страницы.
            Dim sortedPrices As List(Of Decimal) = pagePrices.OrderBy(Function(v) v).ToList()
            ResolvedMedianPriceFound = sortedPrices(sortedPrices.Count \ 2)
        End If

        If pageItems.Count > 0 AndAlso Not String.IsNullOrEmpty(ResolvedCityName) Then
            ResolvedAnyHotelInCity = pageItems.Any(Function(h) Not String.IsNullOrEmpty(h.Address) AndAlso
                h.Address.IndexOf(ResolvedCityName, StringComparison.OrdinalIgnoreCase) >= 0)
        End If

        pageNumber = clampedPageNumber
        CurrentPageNumber = pageNumber
        TotalPagesCount = totalPages

        ' Тот же список — для письма «отправить подборку», см. HandleMailRequest.
        MailPageItems = pageItems

        SetWalkZoneDividerIndex(pageItems.Select(Function(h) h.DistanceKm))
        rptHotels.DataSource = pageItems
        rptHotels.DataBind()

        pnlEmpty.Visible = (totalCount = 0)

        ' Выдача пуста — вместо тупика "Отели не найдены" показываем ближайшие города, где
        ' гостиницы есть (см. HotelsDb.GetNearestCitiesWithHotels и разметку под pnlEmpty).
        ' Считается только в этом случае: на странице с результатами запрос был бы лишним.
        '
        ' Фильтры здесь намеренно не учитываются: подсказка отвечает на вопрос "а где вообще
        ' что-то есть", и сузить её теми же звёздами, из-за которых выдача и опустела, значило
        ' бы с большой вероятностью опустошить и её.
        If totalCount = 0 AndAlso (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            NearbyCitiesWithHotels = HotelsDb.GetNearestCitiesWithHotels(
                ResolvedLat, ResolvedLng, HotelsDb.GetCountryIsoCode(ResolvedCountryId), 6)
        End If

        If totalCount = 0 Then
            lblPageInfo.Text = ""
        Else
            lblPageInfo.Text = String.Format("Всего найдено: {0}", totalCount)
            HasPrevPage = (pageNumber > 1)
            HasNextPage = (pageNumber < totalPages)
            PrevPageUrl = PageUrl(pageNumber - 1)
            NextPageUrl = PageUrl(pageNumber + 1)
        End If
    End Sub



    ''' <summary>
    ''' Гостиница bigdata → тот же тип YandexHotel, чтобы блок «на этой улице»
    ''' рисовать существующим шаблоном живой карточки без второй копии разметки.
    ''' LocalMatch сохраняет ссылку на исходную запись — HotelMicrodata берёт из неё
    ''' число отзывов. Поля номера тарифа пустые: в статике их нет.
    ''' </summary>
    ''' <summary>
    ''' Загружает блок «Гостиницы на этой улице» одним точечным запросом по индексу
    ''' bigdata.dbo.Hotels.street_id = ResolvedStreetId (FetchStreetMatchedHotels: один
    ''' точечный запрос, без тяжёлого повтора поиска всей выдачи).
    ''' Возвращает множество hotel_id для исключения этих отелей из основного списка.
    ''' </summary>
    Private Function LoadStreetMatchedHotels(lat As Double, lng As Double) As HashSet(Of String)
        Dim matchedIds As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        StreetMatchedHotels = New List(Of YandexHotel)()

        If ResolvedStreetId <= 0 Then
            Return matchedIds
        End If

        ' Один точечный запрос по индексу street_id. Внутри — только первый URL фото
        ' через JSON_VALUE, без чтения многокилобайтного images_json целиком.
        Dim matchedHotels As List(Of BigDataHotel) = HotelsDb.FetchStreetMatchedHotels(ResolvedStreetId)
        For Each matched As BigDataHotel In matchedHotels
            matched.DistanceKm = HotelsDb.HaversineDistanceKm(lat, lng, matched.Latitude, matched.Longitude)
            StreetMatchedHotels.Add(ToStreetMatchedHotel(matched))
            matchedIds.Add(matched.HotelId)
        Next

        StreetMatchedHotels = StreetMatchedHotels.
            OrderBy(Function(h) If(h.DistanceKm, Double.MaxValue)).
            ThenBy(Function(h) h.Name).
            ToList()

        Return matchedIds
    End Function
    Private Shared Function ToStreetMatchedHotel(h As BigDataHotel) As YandexHotel
        Dim item As New YandexHotel()
        item.HotelId = h.HotelId
        item.Name = h.Name
        item.Address = h.Address
        item.CityName = h.City
        item.Stars = h.Stars
        item.Rating = h.Rating
        item.Price = h.Price
        item.Currency = h.Currency
        item.ImageUrl = h.ImageUrl
        If h.ImageUrls IsNot Nothing Then item.ImageUrls = h.ImageUrls
        item.AccommType = h.TypeHotel
        item.Latitude = h.Latitude
        item.Longitude = h.Longitude
        item.DistanceKm = h.DistanceKm
        item.LandingUrl = h.HotelUrl
        item.LocalMatch = h
        Return item
    End Function
    ' ---- Обёртки над общими функциями форматирования ----

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function

    Protected Function AmenityIconClass(amenityKey As String) As String
        Return HotelsFormat.AmenityIconClass(amenityKey)
    End Function

    Protected Function Coord(value As Object) As String
        Return HotelsFormat.Coord(value)
    End Function

    ''' <summary>
    ''' data-map-url для карточки (map-fullscreen-claude.js) — обычно HotelUrl, но у части
    ''' bigdata-отелей его нет (не заполнен при парсинге), тогда синтетическая ссылка-якорь
    ''' по координатам, как для локальной выдачи на Search_yandex.aspx — нужна только чтобы
    ''' скрипт не путал карточки друг с другом, реального перехода не даёт.
    ''' </summary>
    ''' <summary>
    ''' Вести ли выдачу этой страницы через фид Островка (bigdata.dbo.PartnerFeed) вместо
    ''' bigdata.dbo.Hotels. Решает страна города (см. HotelsDb.UsesOstrovokFeed), поэтому
    ''' правило одно для городского лендинга и для всех лендингов объектов: страна у них
    ''' берётся из одного и того же справочника городов.
    '''
    ''' Результат кэшируется на запрос: его спрашивают и выдача, и карта, а внутри он читает
    ''' ISO-код страны (сам по себе кэшированный, но лишний поход в кэш тут ни к чему).
    ''' </summary>
    Private _usesOstrovokFeedCache As Boolean? = Nothing

    ' Protected, а не Private: разметка (кнопка выбора валюты в шапке и скрытое поле формы)
    ' спрашивает это напрямую, а Private-члены кода страницы разметке недоступны — BC30390.
    Protected Function UsesOstrovokFeed() As Boolean
        If Not _usesOstrovokFeedCache.HasValue Then
            _usesOstrovokFeedCache = HotelsDb.UsesOstrovokFeed(ResolvedCountryId)
        End If
        Return _usesOstrovokFeedCache.Value
    End Function

    ''' <summary>
    ''' Один вызов поиска для выдачи — либо процедура usp_LandingHotelSearch по
    ''' bigdata.dbo.Hotels, либо фид Островка (см. UsesOstrovokFeed). Обе функции возвращают
    ''' один и тот же LandingSearchResult, поэтому дальше в BindResults ветки нет.
    '''
    ''' Фильтр по минимальной оценке гостей убран из UI, параметр всегда Nothing — у фида
    ''' Островка оценок нет вовсе, и передавать их туда было бы нечем.
    ''' </summary>
    ''' <summary>
    ''' Как назвать источник выдачи в диагностическом счётчике внизу разметки: там стояло
    ''' жёстко "usp_LandingHotelSearch", а у белорусских страниц это уже другая процедура, и
    ''' подпись врала.
    ''' </summary>

    ' ---- Живые цены Островка на лендинге ----

    ''' <summary>
    ''' Цены в карточках — живые, с запроса к Островку, а не из выгрузки фида. True только
    ''' если запрос реально был и удался; разметка на этом не завязана (цена рисуется
    ''' одинаково), но по полю видно состояние страницы в диагностике.
    ''' </summary>
    Protected OstrovokLivePricesApplied As Boolean = False

    ''' <summary>
    ''' Сколько заняло обращение к Островку за живыми ценами, мс, и был ли ответ взят из
    ''' кэша приложения. Нужны в служебном комментарии внизу разметки: без них из общего
    ''' времени страницы не видно, что именно её держит — запрос к партнёру, SQL или
    ''' сборка самой страницы.
    ''' </summary>
    Protected OstrovokLiveMs As Long = 0
    Protected OstrovokLiveFromCache As Boolean = False

    ''' <summary>Цен в кэше не было, обновление поставлено в фон — страница собрана на
    ''' фидовых ценах. Для счётчика внизу разметки: иначе "из фида" не отличить от
    ''' состояния, когда живые цены вообще не запрашиваются (робот, нет ключей).</summary>
    Protected OstrovokLiveWarmQueued As Boolean = False

    ''' <summary>
    ''' True — с фильтром по родной валюте страны выдача оказалась пустой, и страница
    ''' собрана без него (см. RunLandingSearch). Видно в служебном счётчике внизу разметки:
    ''' иначе "фильтр валюты работает" не отличить от "в этой стране цен в фиде нет вовсе".
    ''' </summary>
    Protected FeedCurrencyFilterDropped As Boolean = False

    ''' <summary>Скольким карточкам страницы досталась живая цена. Остальные показывают
    ''' фидовую — для счётчика внизу разметки, чтобы различать "живые цены работают" и
    ''' "живой ответ пришёл, но этих гостиниц в нём нет".</summary>
    Protected OstrovokLivePricesCount As Integer = 0

    ''' <summary>Сколько карточек на странице всего — знаменатель к OstrovokLivePricesCount.</summary>
    Protected OstrovokLivePageCount As Integer = 0

    ''' <summary>Сколькими hid ограничена выдача по живым ценам (см. OstrovokLiveHidsCsv).
    ''' Ноль — фильтр не применялся, выдача прежняя. Для счётчика внизу разметки: по нему
    ''' видно, почему гостиниц найдено меньше, чем есть в фиде.</summary>
    Protected OstrovokLiveHidsCount As Integer = 0

    ''' <summary>
    ''' Применялся ли фильтр цены по живым ценам (см. OstrovokLiveHidsCsv). Видно в
    ''' служебном комментарии внизу страницы: по нему сразу понятно, отобрала ли страница по
    ''' тем числам, которые показывает, или осталась на фидовых — живых цен ещё нет.
    ''' </summary>
    Protected OstrovokLivePriceFilterApplied As Boolean = False

    ''' <summary>
    ''' Код страны фида для этой страницы ("KZ"). Им определяется валюта цен по умолчанию
    ''' (см. OstrovokApiClient.ResolveCurrency), и по нему же карта дозагружает метки, не
    ''' просматривая фид всех стран. "" — город не из стран Островка.
    '''
    ''' Кэшируется на запрос по той же причине, что UsesOstrovokFeed выше: спрашивают его и
    ''' выдача, и подписи цен, и карта, а внутри он читает ISO-код страны.
    ''' </summary>
    Private _ostrovokCountryCodeCache As String = Nothing

    Protected Function OstrovokCountryCode() As String
        If _ostrovokCountryCodeCache Is Nothing Then
            _ostrovokCountryCodeCache = HotelsDb.OstrovokFeedCountryCode(ResolvedCountryId)
        End If
        Return _ostrovokCountryCodeCache
    End Function

    ''' <summary>Валюта цен страницы: из адреса (cur), иначе своя валюта страны города —
    ''' см. OstrovokApiClient.ResolveCurrency.</summary>
    Protected Function SelectedOstrovokCurrency() As String
        Return OstrovokApiClient.ResolveCurrency(Q("cur"), OstrovokCountryCode())
    End Function

    ''' <summary>
    ''' Подпись кнопки валюты — знак и код ("₸ KZT"). У валют без своего знака (BYN)
    ''' CurrencySymbol возвращает сам код, и подпись вышла бы "BYN BYN" — тогда показываем
    ''' его один раз.
    ''' </summary>
    Protected Function CurrencyButtonLabel() As String
        Dim code As String = SelectedOstrovokCurrency()
        Dim sign As String = HotelsFormat.CurrencySymbol(code)
        If String.Equals(sign, code, StringComparison.Ordinal) Then
            Return code
        End If
        Return sign & " " & code
    End Function

    ''' <summary>
    ''' Кнопка валюты в мобильной панели (Footer.ascx). Ставится отсюда, а не в самой панели:
    ''' про Островок и выбранную валюту знает страница, а панель общая для всего сайта. На
    ''' телефоне это единственная кнопка валюты: шапку (.site-header) там скрывает site.css.
    ''' </summary>
    Protected Sub Page_PreRender(sender As Object, e As EventArgs) Handles Me.PreRender
        If SiteFooterControl Is Nothing Then
            Return
        End If

        SiteFooterControl.ShowCurrencyButton = UsesOstrovokFeed()
        SiteFooterControl.CurrencyButtonLabel = CurrencyButtonLabel()
    End Sub

    Protected ReadOnly Property OstrovokCurrencyOptions As List(Of KeyValuePair(Of String, String))
        Get
            Return OstrovokApiClient.CurrencyOptions
        End Get
    End Property

    ''' <summary>
    ''' Даты для перехода в поиск по выбору валюты — те же сутки, на которые эта страница
    ''' считает живые цены и собирает ссылки на отели ("завтра-послезавтра"). Иначе цена,
    ''' увиденная на лендинге, и цена в поиске считались бы на разные дни, и переход
    ''' выглядел бы как подмена.
    ''' </summary>
    Protected Function CurrencySearchCheckIn() As String
        Return DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    Protected Function CurrencySearchCheckOut() As String
        Return DateTime.Today.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Подпись места для поля "Куда поедете?" на странице поиска. Берётся та же строка, что
    ''' эта страница кладёт в свою форму поиска (SearchFormControl.DefaultDestinationText):
    ''' она уже учитывает выбранные район, метро и пляж.
    ''' </summary>
    Protected Function CurrencySearchLocationText() As String
        If SearchFormControl IsNot Nothing AndAlso
           Not String.IsNullOrEmpty(SearchFormControl.DefaultDestinationText) Then
            Return SearchFormControl.DefaultDestinationText
        End If

        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "центр " & ResolvedCityName
        End If

        Return ""
    End Function

    ''' <summary>Знак валюты для подписи фильтра цены.</summary>
    Protected Function PriceFilterCurrencySymbol() As String
        If Not UsesOstrovokFeed() Then
            Return "₽"
        End If
        Return HotelsFormat.CurrencySymbol(SelectedOstrovokCurrency())
    End Function

    Protected Function PriceSliderMax() As Integer
        Return OstrovokApiClient.PriceSliderMax(PriceSliderCurrency())
    End Function

    Protected Function PriceSliderStep() As Integer
        Return OstrovokApiClient.PriceSliderStep(PriceSliderCurrency())
    End Function

    Private Function PriceSliderCurrency() As String
        If Not UsesOstrovokFeed() Then
            Return "RUB"
        End If
        Return SelectedOstrovokCurrency().ToUpperInvariant()
    End Function

    ''' <summary>
    ''' Заменяет фидовые цены страницы живыми — на сутки "завтра-послезавтра" и двух
    ''' взрослых, теми же датами, что уходят в ссылку на отель.
    '''
    ''' Страница сама в сеть не ходит: цены берутся только из кэша приложения, а если их там
    ''' нет — ставится фоновое обновление, и эта отрисовка остаётся на фидовых ценах (см.
    ''' OstrovokApiClient.GetCachedOrWarm). Запрос к партнёру занимает около секунды, и
    ''' первый посетитель платить ею не должен: он получает страницу сразу, живые цены
    ''' достаются следующему заходу.
    '''
    ''' Зачем вообще: в фиде лежит одна цена на гостиницу, без дат и в своей валюте — выбирать
    ''' в ней нечего и пересчитывать нечем. Живой ответ приходит уже в запрошенной валюте, и
    ''' только поэтому на лендинге появляется смысл у кнопки выбора валюты.
    '''
    ''' Гостиницы, которой в живом ответе нет (на эти даты её не продают), на странице
    ''' теперь нет вовсе: её отсекает сама выдача — см. OstrovokLiveHidsCsv. До этой карточки
    ''' дело не доходит, и фидовая цена нигде не показывается. Остался только случай, когда
    ''' фильтр не применялся (живого ответа в кэше нет, страницу собирает робот, процедура
    ''' без @liveHidsCsv): тогда страница, как и раньше, стоит на фидовых ценах.
    '''
    ''' Роботам живые цены не запрашиваем: у API жёсткий лимит частоты, и обходчик выбрал бы
    ''' его за секунды, оставив без цен живых посетителей. Им остаётся фид — для выдачи
    ''' поисковику этого довольно, а страница при этом не ходит во внешний сервис.
    '''
    ''' Фильтр цены работает по ЖИВЫМ ценам — по тем самым, что стоят на карточках (см.
    ''' OstrovokLiveHidsCsv). Живой ответ приходит по всему городу, а не по одной показанной
    ''' странице, поэтому отобрать по нему есть из чего. Пока живого ответа нет (робот,
    ''' холодный кэш), и карточки, и фильтр остаются на фидовых ценах — там они сходятся.
    '''
    ''' Сортировка по цене по-прежнему идёт по фидовым: её делает SQL по всей выдаче, ещё до
    ''' того, как страница узнает живые цены.
    ''' </summary>
    Private OstrovokLiveOffersChecked As Boolean = False
    Private OstrovokLiveOffersCache As List(Of OstrovokSerpHotel) = Nothing

    ''' <summary>
    ''' Живой ответ партнёра по городу (или по радиусу вокруг точки) — из кэша приложения.
    ''' Один раз на запрос: его спрашивают дважды — сначала выдача, чтобы отсечь объекты без
    ''' живой цены (см. OstrovokLiveHidsCsv), потом ApplyOstrovokLivePrices, чтобы подставить
    ''' сами цены. Без памятки на второй вызов пошло бы второе фоновое обновление, то есть
    ''' лишний запрос к партнёру при его лимите в десяток запросов в минуту.
    '''
    ''' Nothing означает "живых цен нет" и приходит в четырёх случаях: страна не Островка,
    ''' ключей партнёра нет, страницу собирает робот (им живые цены не запрашиваем — лимит
    ''' частоты), ответа в кэше ещё нет (тогда обновление ставится в фон, и живые цены
    ''' достанутся следующему заходу). Во всех четырёх страница собирается как раньше — на
    ''' фидовых ценах.
    '''
    ''' Nothing кэшируется тоже: повторный вызов не должен снова ходить за кэшем и снова
    ''' ставить фоновое обновление.
    ''' </summary>
    Private Function OstrovokLiveOffers(lat As Double, lng As Double) As List(Of OstrovokSerpHotel)
        If OstrovokLiveOffersChecked Then
            Return OstrovokLiveOffersCache
        End If
        OstrovokLiveOffersChecked = True

        If Not UsesOstrovokFeed() OrElse Not OstrovokApiClient.IsConfigured() Then
            Return Nothing
        End If
        If RateLimiter.IsLikelyCrawler(HttpContext.Current) Then
            Return Nothing
        End If

        Dim checkIn As String = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        Dim checkOut As String = DateTime.Today.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        Dim currency As String = SelectedOstrovokCurrency()

        Dim client As New OstrovokApiClient()

        Dim regionId As Integer = 0
        If OstrovokApiClient.PrefersRegionSearch() Then
            regionId = HotelsDb.FindOstrovokRegionId(ResolvedCityName, ResolvedCountryId)
        End If

        Dim liveWatch As Stopwatch = Stopwatch.StartNew()

        ' Цены берутся только из кэша приложения. В сеть эта страница не ходит: запрос к
        ' партнёру занимает около секунды, и заставлять первого посетителя ждать её незачем —
        ' он увидит цены из фида, а живые подтянутся к следующему заходу, своему или чужому.
        ' Обновление при этом ставится в фон прямо здесь (см. GetCachedOrWarm).
        Dim offers As List(Of OstrovokSerpHotel) = client.GetCachedOrWarm(
            OstrovokApiClient.PrefersRegionSearch(), regionId, lat, lng, checkIn, checkOut,
            OstrovokLiveAdults, OstrovokApiClient.Residency(), OstrovokApiClient.Language(), currency)

        liveWatch.Stop()
        OstrovokLiveMs = liveWatch.ElapsedMilliseconds
        OstrovokLiveFromCache = client.LastFromCache

        ' Цен в кэше ещё нет — страница остаётся на фидовых, как и была до этой правки.
        If offers Is Nothing Then
            OstrovokLiveWarmQueued = True
            Return Nothing
        End If

        OstrovokLiveOffersCache = offers
        Return offers
    End Function

    ''' <summary>
    ''' Список hid для @liveHidsCsv: гостиницы, у которых партнёр отдал живую цену на сутки
    ''' "завтра-послезавтра". Выдача ограничивается ими, остальные на страницу не попадают.
    '''
    ''' Зачем. В фиде цена одна на гостиницу, без дат, и сама выгрузка разовая — все цены в
    ''' ней одного возраста, возраста загрузки. Пока фидовая цена оставалась у тех, кого на
    ''' эти даты не продают, на странице висели числа месячной давности. Так просил владелец:
    ''' таких объектов в выдаче не показывать.
    '''
    ''' Пустая строка означает "не фильтровать" — и это важно: передать процедуре пустой
    ''' список значило бы "ни одна гостиница не подходит", то есть пустой лендинг. Поэтому
    ''' пусто возвращается во всех случаях, когда живого ответа нет (см. OstrovokLiveOffers),
    ''' а также когда он пришёл, но цен в нём нет ни у кого: лучше прежняя выдача на фидовых
    ''' ценах, чем страница без гостиниц.
    '''
    ''' Отбираются только предложения С ценой: гостиница, попавшая в ответ без тарифа, живой
    ''' цены всё равно не даст, и держать её в выдаче незачем.
    '''
    ''' Запятая в hid разделила бы список пополам, и в выдачу попал бы мусор, — такие hid
    ''' пропускаем. У партнёра это короткое число строкой, так что случай гипотетический.
    ''' </summary>
    Private Function OstrovokLiveHidsCsv(lat As Double, lng As Double,
                                         priceMin As Double?, priceMax As Double?,
                                         ByRef priceApplied As Boolean) As String
        priceApplied = False

        Dim offers As List(Of OstrovokSerpHotel) = OstrovokLiveOffers(lat, lng)
        If offers Is Nothing OrElse offers.Count = 0 Then
            Return ""
        End If

        ' Фильтр цены — здесь, по живым ценам, а не в SQL по фидовым. Иначе страница
        ' отбирает по одной цене, а показывает другую, и фильтр выглядит сломанным: в фиде
        ' цена одна на гостиницу, без дат и в родной валюте страны, а на карточке стоит
        ' живая — на сутки «завтра-послезавтра» и в выбранной валюте. Числа расходятся
        ' всегда, а при смене валюты расходятся на порядки.
        '
        ' Отбирать есть из чего: живой ответ приходит по всему городу (или радиусу), а не
        ' по одной показанной странице, и список hid из него и так уходит в процедуру.
        Dim wantsPrice As Boolean = priceMin.HasValue OrElse priceMax.HasValue

        ' Живая цена спрашивается на одни сутки (см. OstrovokLiveOffers: заезд завтра,
        ' выезд послезавтра), поэтому TotalPrice и есть цена за ночь — ровно та величина,
        ' которой подписан фильтр. Делить ни на что не нужно.
        Dim hids As New List(Of String)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        For Each offer As OstrovokSerpHotel In offers
            If offer.TotalPrice.HasValue AndAlso Not String.IsNullOrEmpty(offer.Hid) AndAlso
               offer.Hid.IndexOf(","c) < 0 AndAlso seen.Add(offer.Hid) Then

                ' seen.Add выше уже сработал, и к этому hid мы больше не вернёмся: решает
                ' ПЕРВОЕ предложение. Так же выбирает цену для карточки
                ' ApplyOstrovokLivePrices — отбор и показ обязаны смотреть на одно и то же
                ' число.
                If wantsPrice Then
                    Dim perNight As Decimal = offer.TotalPrice.Value

                    If priceMin.HasValue AndAlso perNight < CDec(priceMin.Value) Then
                        Continue For
                    End If

                    If priceMax.HasValue AndAlso perNight > CDec(priceMax.Value) Then
                        Continue For
                    End If
                End If

                hids.Add(offer.Hid)
            End If
        Next

        ' Отбор по цене состоялся — даже если не подошёл никто. Вызывающий по этому признаку
        ' снимает фидовый фильтр цены в SQL и отличает «фильтра не было» от «не подошло
        ' ничего»: и то и другое даёт пустой список, а значат они разное.
        priceApplied = wantsPrice

        If hids.Count = 0 Then
            Return ""
        End If

        OstrovokLiveHidsCount = hids.Count
        Return String.Join(",", hids)
    End Function

    Private Sub ApplyOstrovokLivePrices(pageItems As List(Of BigDataHotel), lat As Double, lng As Double)
        If pageItems Is Nothing OrElse pageItems.Count = 0 Then
            Return
        End If

        Dim offers As List(Of OstrovokSerpHotel) = OstrovokLiveOffers(lat, lng)
        If offers Is Nothing Then
            Return
        End If

        OstrovokLivePageCount = pageItems.Count

        Dim byHid As New Dictionary(Of String, OstrovokSerpHotel)(StringComparer.OrdinalIgnoreCase)
        For Each offer As OstrovokSerpHotel In offers
            If Not String.IsNullOrEmpty(offer.Hid) AndAlso Not byHid.ContainsKey(offer.Hid) Then
                byHid(offer.Hid) = offer
            End If
        Next

        ' Гостиницы, которой в живом ответе нет, на странице обычно уже нет: выдача
        ' ограничена списком hid с живой ценой (см. OstrovokLiveHidsCsv). Эта ветка остаётся
        ' для случая, когда фильтр не применился — процедура без @liveHidsCsv ещё не
        ' накатана. Тогда такая карточка, как и раньше, показывает цену из фида: пустая
        ' карточка без цены выглядит сломанной, а на сутки "завтра-послезавтра" живой тариф
        ' есть далеко не у всех квартир. Подмены валют при этом нет: каждая карточка
        ' показывает знак СВОЕЙ валюты (hotel.Currency), живую у одних и фидовую у других.
        For Each hotel As BigDataHotel In pageItems
            Dim offer As OstrovokSerpHotel = Nothing
            If byHid.TryGetValue(If(hotel.HotelId, ""), offer) AndAlso offer.TotalPrice.HasValue Then
                hotel.Price = offer.TotalPrice
                hotel.Currency = offer.Currency
                OstrovokLivePricesCount += 1
            End If
        Next

        OstrovokLivePricesApplied = True
    End Sub

    ''' <summary>
    ''' Сколько гостей считаем на лендинге. Двое — то же число, что уходит в ссылку на отель
    ''' (см. HotelsFormat.OstrovokHotelUrl): цена на странице и цена по переходу должны быть
    ''' посчитаны на одних и тех же гостей.
    ''' </summary>
    Private Const OstrovokLiveAdults As Integer = 2

    ''' <summary>
    ''' Валюта, которой ограничивается выдача фида: в ней должна быть цена, иначе гостиница
    ''' в выдачу не попадает. "" — не ограничивать.
    '''
    ''' Правило одно для всех стран Островка: Белоруссия — BYN, Казахстан — KZT, Узбекистан
    ''' — UZS и так далее по списку OstrovokApiClient.CountryCurrency, тому же, по которому
    ''' выбирается валюта запроса живых цен.
    '''
    ''' Берётся именно валюта страны, а не выбранная человеком: ту он меняет кнопкой в шапке,
    ''' и при переключении, скажем, на доллары выдача опустела бы целиком.
    '''
    ''' Страна не из списка — "" и никакого фильтра: выдача как была.
    ''' </summary>
    Protected Function FeedCurrencyFilter() As String
        Dim code As String = OstrovokCountryCode()
        If String.IsNullOrEmpty(code) Then
            Return ""
        End If
        Return OstrovokApiClient.CountryCurrency(code)
    End Function

    Protected Function SqlSourceName() As String
        Return If(UsesOstrovokFeed(), "usp_OstrovokLandingHotelSearch", "usp_LandingHotelSearch")
    End Function

    ''' <summary>
    ''' Короткий кэш результата тяжёлого usp_LandingHotelSearch для статических уличных
    ''' и городских лендингов (5 минут). Цель владельца — уложить ответ страницы в 100 мс:
    ''' на улицах сам usp занимает ~80–150 мс, а общегородская Москва — ~0,7–0,9 с,
    ''' поэтому на повторных просмотрах тот же результат берётся из HttpRuntime.Cache.
    ''' Ключ — адрес страницы (PathAndQuery содержит page/сортировку/фильтры/даты) +
    ''' street_id или city_id + PageSize. Только nocache=1 кэш обходит. Для живого
    ''' поиска, Островка и остальных лендингов поведение не меняется.
    ''' </summary>
    Private Function RunLandingSearchCached(lat As Double, lng As Double, radius As Double,
                                            starsCsv As String, typesCsv As String, amenitiesCsv As String,
                                            priceMin As Double?, priceMax As Double?,
                                            sortBy As String, pageNumber As Integer) As LandingSearchResult
        ' Городская посадочная теперь тоже общегородская: Москва отдаёт больше тысячи
        ' отелей в радиусе 50 км, и usp_LandingHotelSearch занимает ~0.7–0.9 с на
        ' каждом запросе. После первого расчёта короткий кэш отдаёт ту же выборку мгновенно.
        ' Города Островка не кэшируем: у них живой партнёрский список и свои цены.
        Dim cacheableCity As Boolean = IsPlainCityLanding() AndAlso Not UsesOstrovokFeed()
        If (ResolvedStreetId <= 0 AndAlso Not cacheableCity) OrElse ShouldUseLiveYandexSearch() OrElse Q("nocache") = "1" Then
            Return RunLandingSearch(lat, lng, radius, starsCsv, typesCsv, amenitiesCsv,
                                    priceMin, priceMax, sortBy, pageNumber)
        End If

        ' v3: после смены окна свежести на 2 недели и включения всех типов старые
        ' записи (в т.ч. уличные) не переиспользуются.
        Dim scope As String
        If ResolvedStreetId > 0 Then
            scope = "landing_street_search_v3|" & ResolvedStreetId.ToString(CultureInfo.InvariantCulture)
        Else
            scope = "landing_city_search_v3|" & ResolvedCityId.ToString(CultureInfo.InvariantCulture)
        End If
        Dim key As String = scope & "|" & PageSize.ToString(CultureInfo.InvariantCulture) &
                            "|" & Request.Url.PathAndQuery
        Dim cached As LandingSearchResult = TryCast(HttpRuntime.Cache(key), LandingSearchResult)
        If cached IsNot Nothing Then
            ' В комментарии страницы этот показатель значит время именно SQL-поиска;
            ' на попадании в кэш SQL не выполнялся — показываем 0, а не старое время.
            cached.ElapsedMs = 0
            Return cached
        End If

        Dim fresh As LandingSearchResult = RunLandingSearch(lat, lng, radius, starsCsv, typesCsv, amenitiesCsv,
                                                            priceMin, priceMax, sortBy, pageNumber)
        If fresh IsNot Nothing AndAlso fresh.TotalCount > 0 Then
            HttpRuntime.Cache.Insert(key, fresh, Nothing, DateTime.UtcNow.AddMinutes(5),
                                     System.Web.Caching.Cache.NoSlidingExpiration)
        End If
        Return fresh
    End Function
    Private Function RunLandingSearch(lat As Double, lng As Double, radius As Double,
                                      starsCsv As String, typesCsv As String, amenitiesCsv As String,
                                      priceMin As Double?, priceMax As Double?,
                                      sortBy As String, pageNumber As Integer,
                                      Optional pageSizeOverride As Integer = 0) As LandingSearchResult
        ' Передаётся только для добора всей выдачи под блок «на этой улице»; обычно 0.
        Dim effectivePageSize As Integer = If(pageSizeOverride > 0, pageSizeOverride, PageSize)

        If UsesOstrovokFeed() Then
            ' Выдача отбирается по РОДНОЙ валюте страны: в выгрузке остаются только те
            ' гостиницы, у которых цена указана в ней (Белоруссия — BYN, Казахстан — KZT и
            ' так далее). Цену в чужой валюте не показываем и не пересчитываем.
            '
            ' Почему отбор, а не пересчёт по курсу. Пересчёт тут был — по ежедневной
            ' выгрузке ЦБ — и на минской странице выдал "≈3 BYN" за ночь, цену заведомо
            ' неверную. Он убран вместе с самим обращением к ЦБ: цена, посчитанная нами,
            ' всё равно осталась бы оценкой, а партнёр берёт по своему курсу. Показать
            ' меньше гостиниц, зато с ценой, которую прислал источник, — честнее.
            '
            ' Берётся валюта СТРАНЫ, а не выбранная человеком кнопкой в шапке: ту он меняет
            ' произвольно, и при переключении, скажем, на доллары выдача опустела бы целиком.
            Dim currencyFilter As String = FeedCurrencyFilter()

            ' Список гостиниц с живой ценой: ими и ограничивается выдача, чтобы объектов
            ' со старой ценой из выгрузки на странице не было (см. OstrovokLiveHidsCsv).
            ' Там же к нему применён и фильтр цены — по живым ценам, то есть по тем самым
            ' числам, которые стоят на карточках. Пусто — фильтра нет, выдача прежняя.
            Dim livePriceApplied As Boolean = False
            Dim liveHids As String = OstrovokLiveHidsCsv(lat, lng, priceMin, priceMax, livePriceApplied)

            ' Фидовый фильтр цены в SQL — только пока живых цен нет вовсе (их не спрашивают
            ' у робота, и в холодном кэше их ещё нет). Тогда и на карточках стоят фидовые
            ' цены, так что фильтр по ним честен. А когда живые есть, второй отбор по
            ' фидовым выкинул бы гостиницы, чья показанная цена в диапазон как раз попала.
            Dim sqlPriceMin As Double? = priceMin
            Dim sqlPriceMax As Double? = priceMax

            OstrovokLivePriceFilterApplied = livePriceApplied

            If livePriceApplied Then
                sqlPriceMin = Nothing
                sqlPriceMax = Nothing

                ' Ни одна показанная цена в диапазон не попала. Пустая выдача — это и есть
                ' верный ответ, и процедуру звать не за чем: пустой список hid значит для
                ' неё «не ограничивать», то есть показать всё и сделать вид, что фильтра не
                ' было. Именно так это и выглядело до правки.
                If liveHids.Length = 0 Then
                    Return New LandingSearchResult()
                End If
            End If

            Dim filtered As LandingSearchResult = HotelsDb.SearchOstrovokLandingHotelsPage(
                lat, lng, radius, ResolvedCountryId, starsCsv, typesCsv, amenitiesCsv,
                sqlPriceMin, sqlPriceMax, sortBy, pageNumber, effectivePageSize,
                SelectedOstrovokCurrency(), currencyFilter, liveHids)

            ' С фильтром валюты не нашлось ничего — показываем выдачу без него. Это не
            ' отмена правила, а защита от пустой страницы: есть страны, где цен в выгрузке
            ' нет вовсе (по Украине 8415 строк и ровно ноль с ценой), и для них фильтр
            ' означал бы пустой лендинг. Там, где цены есть, эта ветка не срабатывает.
            '
            ' Повторный запрос стоит одного лишнего обращения к базе и только на пустой
            ' выдаче — то есть на странице, которая и так ничего не показывает.
            If String.IsNullOrEmpty(currencyFilter) OrElse
               (filtered IsNot Nothing AndAlso filtered.TotalCount > 0) Then
                Return filtered
            End If

            FeedCurrencyFilterDropped = True

            Return HotelsDb.SearchOstrovokLandingHotelsPage(
                lat, lng, radius, ResolvedCountryId, starsCsv, typesCsv, amenitiesCsv,
                sqlPriceMin, sqlPriceMax, sortBy, pageNumber, effectivePageSize,
                SelectedOstrovokCurrency(), "", liveHids)
        End If

        ' 31.12.2026: городская посадочная (/moskva/1 и аналоги) — общегородская,
        ' а не «центр в радиусе 3 км». Передаём большой targetCount для городской
        ' выдачи, включая фильтры по звёздам/типам/цене: тогда SP не остановится
        ' на первых 80 отелях в 3 км, а дойдёт до maxRadius запроса — 50 км у города
        ' или 10 км у выбранной локации. Явный radius=3 в query останется 3 км.
        ' У точечных лендингов всё по-старому: параметр не передан, default 80.
        Dim cityWideTarget As Integer? = Nothing
        If IsPlainCityLanding() Then cityWideTarget = 1000000

        Return HotelsDb.SearchLandingHotelsPage(
            lat, lng, radius, ResolvedCityId, starsCsv, typesCsv, amenitiesCsv,
            priceMin, priceMax, CType(Nothing, Double?), FreshPriceDaysForSearch(),
            sortBy, pageNumber, effectivePageSize, RequireFreshPriceStampForSearch(),
            RandomSortSeed(sortBy), cityWideTarget)
    End Function

    ''' <summary>
    ''' Сколько дней цена считается свежей в выдаче лендингов. Четырнадцать суток
    ''' (2 недели) — по просьбе владельца (было 10, до того 1/3/5/7). Окно применяется ко всем лендингам, а
    ''' требование непустой отметки времени остаётся отдельным признаком
    ''' RequireFreshPriceStampForSearch (см. ниже).
    '''
    ''' ВАЖНО, чего это окно НЕ делает: гостиницу с пустой отметкой времени оно не
    ''' отсекает. Такая цена не «свежая» и не «несвежая», она неизвестной давности, и
    ''' проходит ли она фильтр — решает отдельный признак, RequireFreshPriceStampForSearch
    ''' (сейчас он стоит только на обычной странице города). Полный разбор — в шапке
    ''' fix_usp_LandingHotelSearch_fresh_price.sql.
    ''' </summary>
    Private Const FreshPriceWindowDays As Integer = 14

    ''' <summary>
    ''' Фильтр по свежести цены — на ВСЕХ лендингах, включая лендинги точки (улица, метро,
    ''' вокзал, ЗАГС и прочие); раньше он включался только на обычном городском лендинге.
    ''' Так просил владелец. Опасение, что на лендингах точки отсечётся треть и без того
    ''' небольшой выдачи, снимает страховка в самой процедуре: если с фильтром не нашлось
    ''' НИ ОДНОЙ гостиницы, последний проход повторяется по максимальному радиусу без
    ''' условия свежести (см. @freshPriceDays в
    ''' fix_usp_LandingHotelSearch_apartments_in_radius.sql) — пустой страницы не будет.
    '''
    ''' Тип результата оставлен Integer? : Nothing по-прежнему означает "параметр процедуре
    ''' не передавать вовсе", и возвращать его снова для какого-то разряда страниц можно
    ''' правкой одной этой функции.
    ''' </summary>
    Private Function FreshPriceDaysForSearch() As Integer?
        Return FreshPriceWindowDays
    End Function

    ''' <summary>
    ''' SEO-гайд «Что рядом…» убран со всех лендингов (решение владельца 30.12.2026):
    ''' генератор и ручка остаются в коде, но блок на страницах больше не выводим.
    ''' </summary>
    Protected Function ShowStreetGuide() As Boolean
        Return False
    End Function

    ''' <summary>Готовый рассказ о месте и отметка, что за ним уже сходили. Разметка
    ''' спрашивает дважды — есть ли текст и сам текст, — а в базу надо сходить один раз;
    ''' пустая строка при этом законный ответ, и отличить её от «ещё не спрашивали»
    ''' может только отдельная отметка. См. StreetGuideReadyHtml.</summary>
    Private StreetGuideReadyChecked As Boolean = False
    Private StreetGuideReadyMarkup As String = ""

    ''' <summary>
    ''' Разряд места и его номер — ОДНОЙ цепочкой на всех, кто про них спрашивает: и
    ''' адрес ручки, и готовый рассказ из базы. Двумя копиями цепочки это разъехалось бы
    ''' при первом же новом разряде места: добавили бы пляж в одну и забыли в другой.
    ''' </summary>
    Private Function StreetGuidePlace(ByRef placeId As Integer) As String
        If ResolvedStreetId > 0 Then
            placeId = ResolvedStreetId
            Return StreetGuide.StreetKind
        End If

        If ResolvedMetroId > 0 Then
            placeId = ResolvedMetroId
            Return StreetGuide.MetroKind
        End If

        If ResolvedVokId > 0 Then
            placeId = ResolvedVokId
            Return StreetGuide.VokKind
        End If

        If ResolvedDistrictId > 0 Then
            placeId = ResolvedDistrictId
            Return StreetGuide.AreaKind
        End If

        If ResolvedStationId > 0 Then
            placeId = ResolvedStationId
            Return StreetGuide.BusKind
        End If

        If ResolvedHallId > 0 Then
            placeId = ResolvedHallId
            Return StreetGuide.HallKind
        End If

        If ResolvedBeachId > 0 Then
            placeId = ResolvedBeachId
            Return StreetGuide.BeachKind
        End If

        placeId = ResolvedCityId
        Return StreetGuide.CityKind
    End Function

    ''' <summary>Адрес, по которому страница просит рассказ. Разряд места — в имени
    ''' параметра, чтобы ручка не гадала: s — улица, m — станция метро.</summary>
    Protected Function StreetGuideUrl() As String
        Dim placeId As Integer = 0
        Dim kind As String = StreetGuidePlace(placeId)

        Return "/streetguide.ashx?" & StreetGuide.ParamName(kind) & "=" &
               placeId.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Готовый рассказ о месте — из памяти приложения или из базы. Пусто, если его ещё
    ''' не написали.
    '''
    ''' Нужен затем, чтобы уже написанный рассказ уезжал в разметку СРАЗУ, а не вторым
    ''' запросом по аяксу. Для человека это текст на месте вместо мерцающих полосок, а
    ''' для поисковика — единственный способ его увидеть вообще: обходчик скрипты не
    ''' выполняет и до низа страницы не долистывает, и весь этот блок до сих пор
    ''' проходил мимо выдачи.
    '''
    ''' cacheOnly := True здесь обязателен. Он означает "отдай готовое, а за новым к
    ''' модели не ходи", и ровно он сохраняет прежний порядок расходов: рассказ пишется
    ''' по-прежнему только по аяксу, то есть только когда до блока долистал живой
    ''' человек. Убери его — и каждый заход обходчика на новый лендинг заказывал бы
    ''' платный рассказ.
    '''
    ''' Считается один раз на отрисовку страницы: разметка спрашивает дважды (есть ли
    ''' текст и сам текст), а обращение к базе должно быть одно.
    ''' </summary>
    Protected Function StreetGuideReadyHtml() As String
        If Not StreetGuideReadyChecked Then
            StreetGuideReadyChecked = True

            Try
                Dim placeId As Integer = 0
                Dim kind As String = StreetGuidePlace(placeId)

                StreetGuideReadyMarkup = StreetGuide.Html(kind, placeId, True)
            Catch ex As Exception
                ' Рассказ — украшение страницы, а не её содержание: его сбой не должен
                ' оборачиваться для посетителя ошибкой. Та же оговорка, что в ручке.
                StreetGuideReadyMarkup = ""
            End Try
        End If

        Return StreetGuideReadyMarkup
    End Function

    ''' <summary>Заголовок блока: у улицы и у станции он разный, потому что и рассказ
    ''' разный — про саму улицу или про то, что вокруг станции.</summary>
    Protected Function StreetGuideHeading() As String
        If ResolvedStreetId > 0 Then
            Return "Что за улица"
        End If

        If ResolvedMetroId > 0 Then
            Return "Что рядом со станцией"
        End If

        If ResolvedVokId > 0 Then
            ' У аэропорта и вокзала одна таблица и один разряд страницы, см. VokUrlSegment.
            Return If(ResolvedVokType = 2, "Что рядом с аэропортом", "Что рядом с вокзалом")
        End If

        If ResolvedDistrictId > 0 Then
            Return "Что за район"
        End If

        If ResolvedStationId > 0 Then
            Return "Что рядом с автовокзалом"
        End If

        If ResolvedHallId > 0 Then
            Return "Что рядом с концертным залом"
        End If

        If ResolvedBeachId > 0 Then
            Return "Что за пляж"
        End If

        Return "Что за город"
    End Function

    ''' <summary>
    ''' Зерно перемешивания для сортировки "вперемешку" — номер суток по московскому
    ''' времени. Nothing, если сортировка другая: тогда параметр процедуре не передаётся
    ''' вовсе (см. HotelsDb.SearchLandingHotelsPage).
    '''
    ''' Почему номер суток, а не случайное число на каждый запрос. Порядок должен быть
    ''' постоянным, пока человек ходит по страницам: со случайным числом вторая страница
    ''' показала бы часть тех же гостиниц, а часть не показала бы вовсе. И кэш страницы
    ''' отдавал бы соседям чужой порядок. Зерно суток и перемешивает, и держит выдачу
    ''' целой: порядок один для всех в эти сутки и другой завтра.
    '''
    ''' Смещение Москвы — то же постоянное число, что и на странице графиков
    ''' (IisLogReader.MoscowOffsetHours): день должен меняться ночью по-московски, а не в
    ''' три часа ночи по UTC.
    ''' </summary>
    Private Function RandomSortSeed(sortBy As String) As Integer?
        If Not String.Equals(sortBy, "random", StringComparison.OrdinalIgnoreCase) Then
            Return Nothing
        End If

        Dim moscowNow As DateTime = DateTime.UtcNow.AddHours(IisLogReader.MoscowOffsetHours)

        Return CInt((moscowNow.Date - New DateTime(2020, 1, 1)).TotalDays)
    End Function

    ''' <summary>
    ''' Требовать ли у цены отметку времени — то есть считать свежей только ту цену, про
    ''' которую мы ЗНАЕМ, когда она обновлялась.
    '''
    ''' Теперь на ВСЕХ лендингах, включая лендинги точки (улица, метро, вокзал, объект).
    ''' Так просил владелец: показывать только тех, у кого price_updated_at не старше
    ''' FreshPriceWindowDays. Цена без отметки времени под это не подходит по определению:
    ''' даты у неё нет вовсе, и «не позднее трёх дней» про неё сказать нельзя.
    '''
    ''' Раньше требование стояло только на обычной странице города, а на лендингах точки
    ''' снималось — чтобы не терять там треть ассортимента (гостиниц без отметки времени
    ''' 38 % от всех с ценой). Это и есть цена нынешнего решения, и она известна заранее.
    '''
    ''' Пустой страницы не будет: в самой процедуре осталась страховка — если с фильтром
    ''' не нашлось НИ ОДНОЙ гостиницы, последний проход повторяется по максимальному
    ''' радиусу без условия свежести вовсе (см.
    ''' fix_usp_LandingHotelSearch_fresh_price_strict.sql). То есть вместо пустоты
    ''' посетитель увидит выдачу как раньше.
    '''
    ''' Вернуть прежнее поведение — вернуть сюда IsPlainCityLanding().
    ''' </summary>
    Private Function RequireFreshPriceStampForSearch() As Boolean
        Return True
    End Function

    ''' <summary>
    ''' Прозрачная ссылка-подложка на всю карточку — см. HotelsFormat.HotelCardLinkHtml,
    ''' там же объяснение, зачем настоящая ссылка вместо window.open.
    '''
    ''' Адрес собирается тем же EnrichedHotelUrl, что и data-map-url у этой же карточки
    ''' (MapCardUrl), — и для локальных карточек, и для карточек живого поиска Яндекса.
    ''' </summary>
    Protected Function HotelCardLink(hotelUrlValue As Object, nameValue As Object, hotelIdValue As Object) As String
        Dim isOwnPage As Boolean = False
        Dim href As String = HotelCardHref(hotelUrlValue, hotelIdValue, isOwnPage)

        If String.IsNullOrEmpty(href) Then
            Return ""
        End If

        If isOwnPage Then
            ' follow:=True — лендинговым карточкам nofollow снят по решению владельца: это
            ' единственный путь поисковика к страницам гостиниц (своей карты сайта у раздела
            ' нет, /sitemap_hotel/* закрыт в robots.txt, а сама страница открыта — index,
            ' follow). У выдачи /online он остаётся и ни на что не влияет: /online закрыт в
            ' robots.txt и отдаёт noindex, nofollow — робота там нет.
            Return HotelsFormat.OwnHotelCardLinkHtml(Convert.ToString(hotelIdValue), Convert.ToString(nameValue),
                                                     follow:=True)
        End If

        Return HotelsFormat.HotelCardLinkHtml(href, Convert.ToString(nameValue))
    End Function

    ''' <summary>
    ''' Куда ведёт карточка выдачи — одно место на оба её звена: прозрачную ссылку на всю
    ''' карточку (HotelCardLink) и кнопку «Наличие мест» (HotelCardCta). Двумя копиями
    ''' этого выбора они разъехались бы при первой же правке, и кнопка уводила бы не туда,
    ''' куда сама карточка.
    '''
    ''' isOwnPage — признак, что адрес наш, а не партнёрский: от него зависят и target, и
    ''' rel, и пометка data-no-ajax.
    '''
    ''' Пустая строка означает «вести некуда»: ни своего адреса, ни партнёрского. Тогда ни
    ''' ссылки, ни кнопки не будет вовсе.
    ''' </summary>
    Private Function HotelCardHref(hotelUrlValue As Object, hotelIdValue As Object,
                                   ByRef isOwnPage As Boolean) As String
        isOwnPage = False

        ' Города из OwnHotelPageCityIds ведут карточку на нашу страницу гостиницы, а не к
        ' партнёру (см. UsesOwnHotelPageLinks). Адрес партнёра при этом никуда не девается:
        ' он остаётся на самой странице гостиницы, в кнопке "Посмотреть цены и забронировать".
        '
        ' Раньше сюда была дописана ещё одна проверка: гостиница должна найтись в bigdata
        ' (OwnHotelPageKnownIds). Она была верна, пока наша страница умела строиться только
        ' по bigdata и на незнакомый id отвечала ошибкой. Теперь не так: нет записи в
        ' bigdata — страница собирается из самого API (hotels/hotel плюс карточка из
        ' hotels/search, см. BuildHotelFromYandexDetails в HotelPage.aspx.vb). Проверка
        ' осталась бы просто способом увести часть гостиниц к партнёру без причины.
        If UsesOwnHotelPageLinks() Then
            Dim hotelId As String = Convert.ToString(hotelIdValue)
            If Not String.IsNullOrEmpty(hotelId) Then
                isOwnPage = True
                Return "/hotel/" & hotelId.Trim()
            End If
            ' id нет или он неизвестен bigdata (так бывает у карточек живого поиска Яндекса) —
            ' молча падаем обратно на ссылку к партнёру. Своя страница такой id всё равно не
            ' покажет: она строится по bigdata и ответила бы 404.
        End If

        Dim hotelUrl As String = Convert.ToString(hotelUrlValue)
        If String.IsNullOrEmpty(hotelUrl) Then
            Return ""
        End If

        Return EnrichedHotelUrl(hotelUrl)
    End Function

    ''' <summary>
    ''' Кнопка «Наличие мест» в правом нижнем углу карточки — просил владелец. Ведёт ровно
    ''' туда же, куда и сама карточка (см. HotelCardHref).
    '''
    ''' Почему настоящая ссылка, а не нарисованная кнопка. Поверх карточки лежит прозрачная
    ''' ссылка на всю её площадь, но .btn-availability поднята над ней (z-index: 2 в
    ''' footer.css — иначе она бы не нажималась вовсе). Значит щелчок по кнопке до той
    ''' ссылки не доходит, и своего адреса у кнопки быть обязано.
    '''
    ''' На телефоне кнопку скрывает footer.css: там достаточно ссылки на всю карточку.
    ''' На десктопе она доступна с клавиатуры и читалки, как и основная ссылка карточки.
    ''' </summary>
    Protected Function HotelCardCta(hotelUrlValue As Object, hotelIdValue As Object) As String
        Dim isOwnPage As Boolean = False
        Dim href As String = HotelCardHref(hotelUrlValue, hotelIdValue, isOwnPage)

        If String.IsNullOrEmpty(href) Then
            Return ""
        End If

        ' data-no-ajax — чтобы перехватчик ссылок в landing.js не принял переход на нашу
        ' страницу гостиницы за подмену выдачи (та же пометка и по той же причине стоит у
        ' прозрачной ссылки, см. HotelsFormat.OwnHotelCardLinkHtml).
        '
        ' Новая вкладка у обеих ветвей: кнопка лежит на той же карточке, что и прозрачная
        ' ссылка, и открываться они должны одинаково. Так же и с rel: у своей страницы ни
        ' nofollow, ни noindex — обход лендинговых карточек владелец открыл (см. выше,
        ' HotelCardLink), и расходиться кнопке с самой карточкой нельзя.
        Dim attrs As String = If(isOwnPage,
                                 " data-no-ajax=""1"" target=""_blank"" rel=""noopener""",
                                 " target=""_blank"" rel=""nofollow noindex noopener""")

        Return "<a class=""btn-availability"" href=""" & HotelsFormat.H(href) & """" & attrs &
               ">Наличие мест ›</a>"
    End Function

    ''' <summary>
    ''' hotel_id с текущей страницы выдачи, которые есть в bigdata.dbo.Hotels, — заполняется
    ''' только у живого поиска Яндекса (см. BindYandexFilteredResults). Nothing означает
    ''' "проверять нечего": у ветки bigdata id и так оттуда.
    ''' </summary>
    Private OwnHotelPageKnownIds As HashSet(Of String) = Nothing

    ''' <summary>
    ''' Показывать ли кнопку помощника по подбору жилья. Ключа API в web.config нет — кнопки
    ''' нет вовсе: нажимать её было бы не на что (см. HotelsApp.AssistantAgent.IsEnabled).
    ''' </summary>
    Protected Function AssistantEnabled() As Boolean
        Return AssistantAgent.IsEnabled()
    End Function

    ''' <summary>
    ''' Что показано на странице — для письма. Заполняется там же, где связывается список
    ''' (BindResults), и ровно тем, что человек видит: иначе в письме оказалась бы другая
    ''' выдача, а обещали мы эту.
    ''' </summary>
    Private MailPageItems As List(Of BigDataHotel) = Nothing

    ''' <summary>Итог отправки для показа под формой. Пусто — ничего не отправляли.</summary>
    Protected MailNotice As String = ""

    ''' <summary>Письмо ушло (True) или не ушло (False). Читается только с непустым MailNotice.</summary>
    Protected MailSent As Boolean = False

    ''' <summary>
    ''' Отправка показанной подборки на почту. Зовётся после того, как список уже связан:
    ''' письмо собирается из ТОГО ЖЕ, что на экране.
    '''
    ''' Обычной формой, без скриптов: форма внизу страницы, адрес в поле, ответ — строкой
    ''' под ней после перезагрузки. Страница и так перезагружается на каждый фильтр, а
    ''' запрос из скрипта потребовал бы своей ручки, своей проверки доступа и своего
    ''' ограничителя частоты — всё это у отправки уже есть внутри ChatMail.
    ''' </summary>
    Private Sub HandleMailRequest()
        If Not String.Equals(Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            Return
        End If

        Dim address As String = Convert.ToString(Request.Form("mail_to"))

        If String.IsNullOrEmpty(address) Then
            Return
        End If

        Dim letter As New ChatHotelSearchResult()
        letter.CityName = ResolvedCityName
        letter.PlaceName = MailPlaceName()

        Dim checkIn As Date? = SelectedCheckInDate()
        Dim checkOut As Date? = SelectedCheckOutDate()

        ' Даты пишем только выбранные человеком: подставить сегодня-завтра значило бы
        ' обещать цены на дни, которых он не просил и которых в выдаче нет.
        If checkIn.HasValue AndAlso checkOut.HasValue Then
            letter.CheckIn = checkIn.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            letter.CheckOut = checkOut.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        End If

        letter.Hotels = MailHotels()

        If letter.Hotels.Count = 0 Then
            MailNotice = "Отправлять нечего: на странице нет подходящих вариантов."
            Return
        End If

        Dim failure As String = ChatMail.SendResults(address, letter, "landing")

        If failure.Length = 0 Then
            MailSent = True
            MailNotice = "Отправили подборку на " & address.Trim() & "."
        Else
            MailNotice = failure
        End If
    End Sub

    ''' <summary>
    ''' Гостиницы для письма — те же, что показаны. В живом режиме на странице стоит
    ''' выдача Яндекса (YandexResults), иначе — страница нашей выдачи (MailPageItems),
    ''' и перепутать их нельзя: списки разные и по составу, и по ценам.
    ''' </summary>
    Private Function MailHotels() As List(Of YandexHotel)
        Dim result As New List(Of YandexHotel)

        If LandingYandexActive Then
            For Each hotel As YandexHotel In YandexResults
                result.Add(hotel)
            Next

            Return result
        End If

        If MailPageItems Is Nothing Then
            Return result
        End If

        ' Переносим в тот вид, в котором письмо умеет их показать. Адрес брони — через
        ' EnrichedHotelUrl, как и ссылки на самой странице: без партнёрских меток переход
        ' из письма не засчитался бы вовсе.
        For Each item As BigDataHotel In MailPageItems
            Dim hotel As New YandexHotel()
            hotel.Name = item.Name
            hotel.Stars = item.Stars
            hotel.Rating = item.Rating
            hotel.Price = item.Price
            hotel.Currency = item.Currency
            hotel.DistanceKm = item.DistanceKm
            hotel.ImageUrl = item.ImageUrl
            hotel.Latitude = item.Latitude
            hotel.Longitude = item.Longitude

            If Not String.IsNullOrEmpty(item.HotelUrl) Then
                hotel.LandingUrl = EnrichedHotelUrl(item.HotelUrl)
            End If

            result.Add(hotel)
        Next

        Return result
    End Function

    ''' <summary>Место внутри города для шапки письма: район, вокзал, улица — что выбрано.</summary>
    Private Function MailPlaceName() As String
        If Not String.IsNullOrEmpty(ResolvedDistrictName) Then
            Return ResolvedDistrictName
        End If

        If Not String.IsNullOrEmpty(ResolvedStreetName) Then
            Return ResolvedStreetName
        End If

        Return ""
    End Function

    ''' <summary>
    ''' Медианная цена показанных вариантов. Именно медиана, а не среднее: одна квартира
    ''' за двести тысяч перекосила бы среднее так, что оно перестало бы отвечать на вопрос
    ''' «сколько это стоит обычно».
    ''' </summary>
    Protected ResolvedMedianPriceFound As Decimal? = Nothing

    ''' <summary>
    ''' СЕЙЧАС НЕ ИСПОЛЬЗУЕТСЯ: блоки «Коротко: жильё …» и «Частые вопросы» убраны со
    ''' страницы по решению владельца, вместе с разметкой FAQPage в head (она обязана
    ''' совпадать с видимым текстом, и без текста ей там не место).
    '''
    ''' Код оставлен целиком и намеренно: вернуть блоки — это вернуть три куска разметки в
    ''' Landing.aspx (условие ShowGeoFacts, список GeoFacts, список GeoFaq) и строку с
    ''' GeoFaqJsonLd в head. Стили (.geo-facts/.geo-faq) тоже на месте, в footer.css.
    ''' </summary>
    ''' <summary>
    ''' Показывать ли блок фактов и вопросов-ответов (GEO).
    '''
    ''' Что это такое. Ответы people и ИИ-поисковиков (Нейро, ChatGPT, Perplexity, обзоры
    ''' Google) собираются из коротких извлекаемых утверждений: число, цена, дата, прямой
    ''' ответ на прямой вопрос. Выдача карточками для этого бесполезна — её не процитируешь.
    ''' Поэтому рядом с ней стоят те же данные словами и цифрами, плюс разметка FAQPage.
    '''
    ''' Показывается на любом лендинге — города, улицы, метро, объекта: вопрос
    ''' подставляется под место (см. GeoWherePhrase), поэтому на странице улицы
    ''' спрашивается про улицу, а не про город. Нужно только, чтобы было о чём говорить:
    ''' на выдаче из трёх гостиниц «фактов» не наберётся — вышла бы пустая страница со
    ''' словами.
    ''' </summary>
    Protected Function ShowGeoFacts() As Boolean
        Return ResolvedHotelsFoundCount >= GeoMinHotels AndAlso
               Not String.IsNullOrEmpty(ResolvedCityName)
    End Function

    ''' <summary>Ниже этого числа вариантов блок не показывается — см. ShowGeoFacts.</summary>
    Private Const GeoMinHotels As Integer = 10

    ''' <summary>
    ''' Короткие факты о жилье в городе — то, что ИИ-поисковик может взять целиком.
    '''
    ''' Все числа берутся из той же выдачи, что показана ниже на странице: ничего не
    ''' придумано и не усреднено по стране. Если числа нет — строки нет вовсе; строка
    ''' «цены уточняйте» не факт, а шум.
    ''' </summary>
    Protected Function GeoFacts() As List(Of String)
        Dim facts As New List(Of String)

        facts.Add("Вариантов жилья в базе: " & N(ResolvedHotelsFoundCount) &
                  If(ResolvedEffectiveRadiusKm > 0,
                     " в радиусе " & GeoRadiusText() & " км" & GeoRadiusFrom(), ""))

        If ResolvedMinPriceFound.HasValue Then
            facts.Add("Самое дешёвое: от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) &
                      " " & PriceFilterCurrencySymbol() & " за ночь")
        End If

        If ResolvedMedianPriceFound.HasValue Then
            facts.Add("Середина цен: около " & FormatPriceWhole(CDbl(ResolvedMedianPriceFound.Value)) &
                      " " & PriceFilterCurrencySymbol() & " за ночь")
        End If

        Dim types As String = GeoTypesText()

        If types <> "" Then
            facts.Add("Типы жилья: " & types)
        End If

        Dim stars As String = GeoStarsText()

        If stars <> "" Then
            facts.Add("По звёздам: " & stars)
        End If

        facts.Add("Данные обновлены " & GeoUpdatedText() & ", цены живые и меняются ежедневно")

        Return facts
    End Function

    ''' <summary>
    ''' Вопросы и ответы о городе. Те же цифры, что в фактах, но сформулированные так, как
    ''' человек спрашивает вслух: именно в таком виде вопрос и приходит в ИИ-поисковик.
    '''
    ''' Ключ — вопрос, значение — ответ. Одним списком на разметку и на JSON-LD: FAQPage
    ''' обязан совпадать с тем, что видно на странице, а два списка разошлись бы при первой
    ''' же правке.
    ''' </summary>
    Protected Function GeoFaq() As List(Of KeyValuePair(Of String, String))
        Dim items As New List(Of KeyValuePair(Of String, String))
        Dim wherePhrase As String = GeoWherePhrase()

        If ResolvedMinPriceFound.HasValue Then
            Dim answer As String = "Самый дешёвый вариант сейчас — от " &
                FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."

            If ResolvedMedianPriceFound.HasValue Then
                answer &= " Середина цен — около " & FormatPriceWhole(CDbl(ResolvedMedianPriceFound.Value)) &
                          " " & PriceFilterCurrencySymbol() & " за ночь."
            End If

            answer &= " Цены живые, от партнёра, и меняются каждый день; на " & GeoUpdatedText() &
                      " в базе " & N(ResolvedHotelsFoundCount) & " вариантов."

            items.Add(New KeyValuePair(Of String, String)("Сколько стоит снять жильё " & wherePhrase & "?", answer))
        End If

        Dim types As String = GeoTypesText()

        If types <> "" Then
            items.Add(New KeyValuePair(Of String, String)(
                "Какое жильё можно снять " & wherePhrase & "?",
                "Сейчас в базе: " & types & ". Фильтр по типу стоит слева от выдачи."))
        End If

        Dim stars As String = GeoStarsText()

        If stars <> "" Then
            items.Add(New KeyValuePair(Of String, String)(
                "Есть ли гостиницы с четырьмя и пятью звёздами " & wherePhrase & "?",
                "По звёздности сейчас так: " & stars & "."))
        End If

        items.Add(New KeyValuePair(Of String, String)(
            "Можно ли получить подборку на почту?",
            "Да. Внизу страницы есть поле для адреса: придёт то, что показано на этой странице, " &
            "с ценами и ссылками."))

        Return items
    End Function

    ''' <summary>
    ''' Типы жилья с числами: «гостиница (120), апартаменты (80)». Число в скобках, а не
    ''' через тире: подписи типов в справочнике стоят в единственном числе, и «гостиница —
    ''' 120» читалось бы коряво, а склонять их по числу ради одной строки незачем.
    '''
    ''' Берём пять самых частых: дальше идут единицы, и строка только распухает. Пусто,
    ''' если счётчиков нет вовсе.
    ''' </summary>
    Private Function GeoTypesText() As String
        If AvailableTypeCounts Is Nothing OrElse AvailableTypeCounts.Count = 0 Then
            Return ""
        End If

        Dim parts As New List(Of String)

        For Each pair As KeyValuePair(Of String, Integer) In
                AvailableTypeCounts.OrderByDescending(Function(x) x.Value).Take(5)
            If pair.Value > 0 Then
                parts.Add(H(GetAccommTypeLabel(pair.Key)).ToLowerInvariant() & " (" & N(pair.Value) & ")")
            End If
        Next

        Return String.Join(", ", parts)
    End Function

    ''' <summary>Звёздность с числами: «5★ (12), 4★ (48)». Без нулей и без «без звёзд»:
    ''' вопрос задают про звёзды, а не про их отсутствие.</summary>
    Private Function GeoStarsText() As String
        If AvailableStarCounts Is Nothing OrElse AvailableStarCounts.Count = 0 Then
            Return ""
        End If

        Dim parts As New List(Of String)

        For Each pair As KeyValuePair(Of Integer, Integer) In
                AvailableStarCounts.Where(Function(x) x.Key > 0 AndAlso x.Value > 0).OrderByDescending(Function(x) x.Key)
            parts.Add(pair.Key & "★ (" & N(pair.Value) & ")")
        Next

        Return String.Join(", ", parts)
    End Function

    ''' <summary>Радиус словами, без лишнего нуля после запятой.</summary>
    Private Function GeoRadiusText() As String
        If ResolvedEffectiveRadiusKm = Math.Floor(ResolvedEffectiveRadiusKm) Then
            Return CInt(ResolvedEffectiveRadiusKm).ToString(CultureInfo.InvariantCulture)
        End If

        Return ResolvedEffectiveRadiusKm.ToString("0.#", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Где именно — одной готовой фразой, которую можно вставить в вопрос: «в Москве»,
    ''' «на Веерной улице в Москве», «у метро Алексеевская», «рядом с Третьяковской
    ''' галереей», «поблизости».
    '''
    ''' Падежи НЕ выдумываются, берутся готовые формы из справочника: у города city_pred,
    ''' у улицы street_pred (та же, из которой собран текст под заголовком, см.
    ''' LandingSeoParagraphs), у вокзала vok_pred (творительный падеж без предлога —
    ''' "Казанским вокзалом", предлог добавляет место вызова),
    ''' у объекта name_tvor (творительный, см. BuildPlaceTitleBase). У метро склонять
    ''' нечего: само слово не склоняется, а название станции в «у метро Алексеевская»
    ''' остаётся как есть.
    '''
    ''' Падежа у объекта нет — пробуем тип объекта: он склоняется по таблице
    ''' (CategoryInstrumentalForms), и выходит «рядом с аквапарком «Карибия»» — ровно тем
    ''' же способом, которым собирается заголовок такой страницы (BuildPlaceTitleWithCategory).
    ''' Нет и типа — остаётся честное «поблизости»: оно верно всегда и ни с чем не спорит,
    ''' а название места человек и так видит в заголовке страницы.
    '''
    ''' Куски экранируются здесь же: фраза уходит и в вопросы на странице, и в разметку
    ''' FAQPage, и собирается конкатенацией — как в заголовках (см. BuildPlaceTitleBase).
    ''' </summary>
    Protected Function GeoWherePhrase() As String
        If IsPlainCityLanding() Then
            ' Trim затем, что CityInPrepositional отдаёт фразу с ведущим пробелом — она
            ' рассчитана на приклеивание к заголовку, а здесь стоит в начале вопроса.
            Return CityInPrepositional(True).Trim()
        End If

        If ResolvedMetroId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMetroName) Then
            Return "у метро " & H(ResolvedMetroName)
        End If

        If ResolvedStreetId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedStreetNamePred) Then
            If StreetMatchedHotels.Count = 0 Then
                Return "рядом с " & StreetNameForNearTitle() & CityInPrepositional(True)
            End If
            Return H(ResolvedStreetNamePred) & CityInPrepositional(True)
        End If

        If ResolvedVokId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVokNamePred) Then
            Return H(ResolvedVokNamePred) & CityInPrepositional(True)
        End If

        If ResolvedDistrictId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedDistrictName) Then
            Return H(DistrictWhereText(ResolvedDistrictName))
        End If

        If ResolvedVetkaId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVetkaNamePred) Then
            Return "рядом с " & H(ResolvedVetkaNamePred) & " линией метро"
        End If

        Dim place As String = GeoPlacePhrase()

        If place <> "" Then
            Return place
        End If

        Return "поблизости"
    End Function

    ''' <summary>
    ''' «рядом с {объектом}» для страницы объекта — музея, торгового центра, парка.
    '''
    ''' Какой именно объект на странице, определяется по непустому названию: названия
    ''' резолвятся по одному, под свой тип страницы (см. Page_Load), и у остальных типов
    ''' в этот момент пусто. Порядок перечисления — тот же, что в GetPageTitle, чтобы при
    ''' сравнении двух мест глазами ничего не терялось.
    '''
    ''' Пустая строка, если падежа нет ни у названия, ни у типа: вызывающий ставит
    ''' «поблизости».
    ''' </summary>
    Private Function GeoPlacePhrase() As String
        Dim rows As String()() = {
            New String() {ResolvedScienceName, ResolvedScienceNameInstr, ResolvedScienceCategory},
            New String() {ResolvedMuseumName, ResolvedMuseumNameInstr, ResolvedMuseumCategory},
            New String() {ResolvedHospitalName, ResolvedHospitalNameInstr, ResolvedHospitalCategory},
            New String() {ResolvedMallName, ResolvedMallNameInstr, ResolvedMallCategory},
            New String() {ResolvedHallName, ResolvedHallNameInstr, ResolvedHallCategory},
            New String() {ResolvedAgencyName, ResolvedAgencyNameInstr, ResolvedAgencyCategory},
            New String() {ResolvedEduName, ResolvedEduNameInstr, ResolvedEduCategory},
            New String() {ResolvedStationName, ResolvedStationNameInstr, ResolvedStationCategory},
            New String() {ResolvedVoenkomatName, ResolvedVoenkomatNameInstr, ResolvedVoenkomatCategory},
            New String() {ResolvedComplexName, ResolvedComplexNameInstr, ResolvedComplexCategory},
            New String() {ResolvedBathhouseName, ResolvedBathhouseNameInstr, ResolvedBathhouseCategory},
            New String() {ResolvedCourtName, ResolvedCourtNameInstr, ResolvedCourtCategory},
            New String() {ResolvedRestaurantName, ResolvedRestaurantNameInstr, ResolvedRestaurantCategory},
            New String() {ResolvedChurchName, ResolvedChurchNameInstr, ResolvedChurchCategory},
            New String() {ResolvedZagsName, ResolvedZagsNameInstr, ResolvedZagsCategory},
            New String() {ResolvedExpoName, ResolvedExpoNameInstr, ResolvedExpoCategory},
            New String() {ResolvedStadiumName, ResolvedStadiumNameInstr, ResolvedStadiumCategory},
            New String() {ResolvedTheaterName, TheaterNameInstrumental(), ResolvedTheaterCategory},
            New String() {ResolvedNightClubName, ResolvedNightClubNameInstr, ResolvedNightClubCategory},
            New String() {ResolvedEmbassyName, ResolvedEmbassyNameInstr, ResolvedEmbassyCategory},
            New String() {ResolvedZooName, ResolvedZooNameInstr, ResolvedZooCategory},
            New String() {ResolvedFsinName, ResolvedFsinNameInstr, ResolvedFsinCategory},
            New String() {ResolvedFactoryName, ResolvedFactoryNameInstr, ResolvedFactoryCategory},
            New String() {ResolvedMfcName, ResolvedMfcNameInstr, ResolvedMfcCategory},
            New String() {ResolvedMosqueName, ResolvedMosqueNameInstr, ResolvedMosqueCategory},
            New String() {ResolvedParkName, ResolvedParkNameInstr, ResolvedParkCategory},
            New String() {ResolvedAquaParkName, ResolvedAquaParkNameInstr, ResolvedAquaParkCategory},
            New String() {ResolvedBeachName, ResolvedBeachNameInstr, ResolvedBeachCategory}
        }

        For Each row As String() In rows
            Dim placeName As String = row(0)
            Dim nameInstr As String = row(1)
            Dim category As String = row(2)

            If String.IsNullOrEmpty(placeName) AndAlso String.IsNullOrEmpty(nameInstr) Then
                Continue For
            End If

            If Not String.IsNullOrEmpty(nameInstr) Then
                Return "рядом с " & H(nameInstr)
            End If

            ' Падежа названия нет — склоняем тип объекта, а название остаётся в кавычках в
            ' именительном: так же собран заголовок такой страницы, см.
            ' BuildPlaceTitleWithCategory.
            Dim kindPhrase As String = CategoryInstrumental(category)

            If kindPhrase.Length > 0 AndAlso Not String.IsNullOrEmpty(placeName) Then
                Dim shortName As String = NameWithoutCategoryPrefix(placeName, category)
                Dim namePart As String = If(shortName.Length = 0, "", " " & QuotedPlaceName(shortName, True))

                Return "рядом " & kindPhrase & namePart
            End If

            Return ""
        Next

        Return ""
    End Function

    ''' <summary>
    ''' «рядом с …» для сниппета объектного лендинга — с категорией объекта, как в
    ''' заголовке (BuildPlaceTitleBaseWithCategory): категория в творительном падеже
    ''' встаёт перед названием, если падежа названия нет («рядом с торговым центром
    ''' Avenue Southwest»), или в скобках после падежа названия («… (концертным залом)»).
    ''' Категория, которая уже есть в самом названии, не повторяется.
    ''' "" — не объектный лендинг.
    ''' </summary>
    Private Function PlaceNearPhrase() As String
        Dim rows As String()() = {
            New String() {ResolvedScienceName, ResolvedScienceNameInstr, ResolvedScienceCategory},
            New String() {ResolvedMuseumName, ResolvedMuseumNameInstr, ResolvedMuseumCategory},
            New String() {ResolvedHospitalName, ResolvedHospitalNameInstr, ResolvedHospitalCategory},
            New String() {ResolvedMallName, ResolvedMallNameInstr, ResolvedMallCategory},
            New String() {ResolvedHallName, ResolvedHallNameInstr, ResolvedHallCategory},
            New String() {ResolvedAgencyName, ResolvedAgencyNameInstr, ResolvedAgencyCategory},
            New String() {ResolvedEduName, ResolvedEduNameInstr, ResolvedEduCategory},
            New String() {ResolvedStationName, ResolvedStationNameInstr, ResolvedStationCategory},
            New String() {ResolvedVoenkomatName, ResolvedVoenkomatNameInstr, ResolvedVoenkomatCategory},
            New String() {ResolvedComplexName, ResolvedComplexNameInstr, ResolvedComplexCategory},
            New String() {ResolvedBathhouseName, ResolvedBathhouseNameInstr, ResolvedBathhouseCategory},
            New String() {ResolvedCourtName, ResolvedCourtNameInstr, ResolvedCourtCategory},
            New String() {ResolvedRestaurantName, ResolvedRestaurantNameInstr, ResolvedRestaurantCategory},
            New String() {ResolvedChurchName, ResolvedChurchNameInstr, ResolvedChurchCategory},
            New String() {ResolvedZagsName, ResolvedZagsNameInstr, ResolvedZagsCategory},
            New String() {ResolvedExpoName, ResolvedExpoNameInstr, ResolvedExpoCategory},
            New String() {ResolvedStadiumName, ResolvedStadiumNameInstr, ResolvedStadiumCategory},
            New String() {ResolvedTheaterName, TheaterNameInstrumental(), ResolvedTheaterCategory},
            New String() {ResolvedNightClubName, ResolvedNightClubNameInstr, ResolvedNightClubCategory},
            New String() {ResolvedEmbassyName, ResolvedEmbassyNameInstr, ResolvedEmbassyCategory},
            New String() {ResolvedZooName, ResolvedZooNameInstr, ResolvedZooCategory},
            New String() {ResolvedFsinName, ResolvedFsinNameInstr, ResolvedFsinCategory},
            New String() {ResolvedFactoryName, ResolvedFactoryNameInstr, ResolvedFactoryCategory},
            New String() {ResolvedMfcName, ResolvedMfcNameInstr, ResolvedMfcCategory},
            New String() {ResolvedMosqueName, ResolvedMosqueNameInstr, ResolvedMosqueCategory},
            New String() {ResolvedParkName, ResolvedParkNameInstr, ResolvedParkCategory},
            New String() {ResolvedAquaParkName, ResolvedAquaParkNameInstr, ResolvedAquaParkCategory},
            New String() {ResolvedBeachName, ResolvedBeachNameInstr, ResolvedBeachCategory}
        }

        For Each row As String() In rows
            Dim placeName As String = row(0)
            Dim nameInstr As String = row(1)
            Dim category As String = row(2)

            If String.IsNullOrEmpty(placeName) AndAlso String.IsNullOrEmpty(nameInstr) Then
                Continue For
            End If

            Dim cleanCategory As String = CategoryForSentence(category)

            If Not String.IsNullOrEmpty(cleanCategory) AndAlso Not String.IsNullOrEmpty(placeName) AndAlso
               placeName.IndexOf(cleanCategory, StringComparison.OrdinalIgnoreCase) >= 0 Then
                cleanCategory = ""
            End If

            If Not String.IsNullOrEmpty(nameInstr) Then
                ' Родовое слово уже внутри падежа названия («театром 42 Аудитория») —
                ' категория в скобках его повторила бы.
                If cleanCategory.Length > 0 AndAlso nameInstr.IndexOf(cleanCategory, StringComparison.OrdinalIgnoreCase) >= 0 Then
                    cleanCategory = ""
                End If

                Dim declinedCategory As String = CategoryInInstrumental(cleanCategory)
                If declinedCategory.Length > 0 Then cleanCategory = declinedCategory

                Return "рядом с " & H(nameInstr) & CategoryInBrackets(cleanCategory)
            End If

            If cleanCategory.Length > 0 Then
                Dim categoryLead As String = CategoryInInstrumental(cleanCategory)
                If categoryLead.Length > 0 Then
                    Return "рядом с " & H(categoryLead) & " " & H(placeName)
                End If
            End If

            Return "рядом с " & H(placeName)
        Next

        Return ""
    End Function
    ''' <summary>
    ''' От чего считается радиус в фактах. На городском лендинге — от центра города, на
    ''' странице улицы, метро или объекта — от самого места: выдача собрана вокруг него
    ''' (см. TryGetReferencePoint), и «от центра» там было бы прямой неправдой.
    ''' </summary>
    Private Function GeoRadiusFrom() As String
        Return If(IsPlainCityLanding(), " от центра", " от этого места")
    End Function

    ''' <summary>
    ''' Сегодняшнее число словами: «21 октября 2026». Для ИИ-поисковика свежесть — половина
    ''' доверия к числу, и дата рядом с ценой говорит ему, что цена не прошлогодняя.
    '''
    ''' Время московское, и смещение берётся тем же постоянным числом, что и на странице
    ''' графиков (IisLogReader.MoscowOffsetHours): в России оно не менялось с 2014 года, а
    ''' заводить ради даты вторую зону — лишний способ разойтись.
    ''' </summary>
    Protected Function GeoUpdatedText() As String
        Return DateTime.UtcNow.AddHours(IisLogReader.MoscowOffsetHours).
            ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("ru-RU"))
    End Function

    ''' <summary>
    ''' Разметка FAQPage для блока вопросов-ответов, строкой JSON-LD.
    '''
    ''' Собирается тем же сериализатором, что и остальной JSON в проекте, а не склейкой
    ''' строк: внутри ответов есть кавычки и знак ₽, и первая же забытая подстановка
    ''' сломала бы разметку всей страницы. Он же экранирует угловые скобки в <, так
    ''' что закрыть тег script изнутри ответа нельзя.
    '''
    ''' Вопросы и ответы берутся из GeoFaq — того самого списка, который печатается на
    ''' странице. Это не аккуратность, а требование: разметка FAQPage, не совпадающая с
    ''' видимым текстом, считается обманом разметки.
    ''' </summary>
    Protected Function GeoFaqJsonLd() As String
        Dim questions As New List(Of Object)

        For Each item As KeyValuePair(Of String, String) In GeoFaq()
            questions.Add(New Dictionary(Of String, Object) From {
                {"@type", "Question"},
                {"name", item.Key},
                {"acceptedAnswer", New Dictionary(Of String, Object) From {
                    {"@type", "Answer"}, {"text", item.Value}}}})
        Next

        Dim root As New Dictionary(Of String, Object) From {
            {"@context", "https://schema.org"},
            {"@type", "FAQPage"},
            {"mainEntity", questions}}

        Dim serializer As New JavaScriptSerializer()
        serializer.MaxJsonLength = Integer.MaxValue

        Return serializer.Serialize(root)
    End Function

    ''' <summary>Разделённые числа: 1 284. Вынесено затем, что в фактах их много.</summary>
    Private Function N(value As Integer) As String
        Return value.ToString("N0", CultureInfo.GetCultureInfo("ru-RU"))
    End Function

    ''' <summary>
    ''' Адрес кнопки помощника — просто /chat, без готового вопроса.
    '''
    ''' Раньше страница собирала вопрос по себе («Подбери жильё: Строгино, Москва. Гостей
    ''' 2.») и отдавала его чату якорем, а чат спрашивал его сразу. Владелец это убрал:
    ''' пусть человек напишет сам. Заодно ушёл и расход на ответ модели, которого никто не
    ''' просил — переход по кнопке стоил денег ещё до первого слова посетителя.
    '''
    ''' Функция оставлена, хотя отдаёт постоянную строку: её зовут две разметки (шапка и
    ''' круглая кнопка), и когда адрес снова станет непостоянным — менять его в одном
    ''' месте, а не искать по разметке.
    ''' </summary>
    Protected Function ChatHref() As String
        Return "/chat"
    End Function

    ''' <summary>
    ''' Показывать ли кнопку перехода в чат-помощник. Решает ChatAccess — то же правило,
    ''' что у самой страницы /chat и у ручки отправки.
    '''
    ''' Правило спрашивается, а не подразумевается: чат можно закрыть обратно одним
    ''' ChatAccess.IsPublic, и тогда /chat начнёт отвечать 404. Кнопка без этой проверки
    ''' осталась бы висеть и звала бы посетителей на несуществующую страницу.
    ''' </summary>
    Protected Function ChatButtonVisible() As Boolean
        Return ChatAccess.ShowEntryButton(Request)
    End Function

    ''' <summary>
    ''' Ведёт ли карточка выдачи на нашу страницу гостиницы, а не к партнёру. Города —
    ''' HotelsDb.UsesOwnHotelPage: правило общее с живым поиском (Search_yandex.aspx.vb), и
    ''' двумя копиями оно разъехалось бы при первой же правке.
    '''
    ''' Выдача из фида Островка — исключение: у тех гостиниц идентификаторы Островка, а
    ''' наша страница строится по hotel_id Яндекса и по чужому номеру не найдёт ничего.
    '''
    ''' Второе исключение — лендинги ресторанов и заводов: они ведут к нам независимо от
    ''' общего выключателя (HotelsDb.OwnHotelPageOnPlaceLandingsOn), и там же объяснено
    ''' зачем.
    '''
    ''' Лендинги отдельных станций метро всегда ведут к партнёру: карточка, кнопка
    ''' «Наличие мест» и карточки карты используют это же правило.
    ''' </summary>
    Protected Function UsesOwnHotelPageLinks() As Boolean
        If UsesOstrovokFeed() Then
            Return False
        End If

        If ResolvedMetroId > 0 Then
            Return False
        End If

        ' Лендинги ресторанов и заводов ведут карточку к нам и тогда, когда общий
        ' выключатель выключен — так решил владелец, см.
        ' HotelsDb.OwnHotelPageOnPlaceLandingsOn. Проверка фида стоит выше намеренно: у
        ' гостиниц Островка свои идентификаторы, и исключение не должно её обходить.
        If (ResolvedRestaurantId > 0 OrElse ResolvedFactoryId > 0) AndAlso
           HotelsDb.OwnHotelPageOnPlaceLandingsOn() Then
            Return True
        End If

        Return HotelsDb.UsesOwnHotelPage(ResolvedCityId)
    End Function

    ''' <summary>
    ''' Адрес карточки для карты (data-map-url). По нему карта строит и балуны, и свои
    ''' карточки сбоку — один источник на всё (см. cardUrl в map-fullscreen-claude.js).
    '''
    ''' Решение «куда вести» общее с самой карточкой выдачи — HotelCardHref: в городах из
    ''' HotelsDb.UsesOwnHotelPage это наша страница гостиницы, в остальных партнёр. Раньше
    ''' карта звала EnrichedHotelUrl напрямую и в Сочи уводила к партнёру с карточки, с
    ''' которой список вёл к нам: с виду одна и та же гостиница открывалась по-разному,
    ''' смотря куда нажали.
    '''
    ''' Пусто — якорь "#local-...": у локальных карточек своей ссылки нет вовсе, нажатие по
    ''' ним только подсвечивает точку на карте.
    ''' </summary>
    Protected Function MapCardUrl(hotelUrlValue As Object, hotelIdValue As Object,
                                  latValue As Object, lngValue As Object) As String
        Dim isOwnPage As Boolean = False
        Dim href As String = HotelCardHref(hotelUrlValue, hotelIdValue, isOwnPage)

        If Not String.IsNullOrEmpty(href) Then
            Return H(href)
        End If

        Return "#local-" & Coord(latValue) & "-" & Coord(lngValue)
    End Function

    ''' <summary>Обёртка над HotelsFormat.EnrichBigDataHotelUrl (см. там) — hotel_url из
    ''' bigdata.dbo.Hotels (локальный поиск, rptHotels) без affiliate_clid и дат заезда/выезда,
    ''' в отличие от LandingUrl живого поиска Яндекса (rptYandexHotels), которая приходит от API
    ''' уже полностью готовой. Используется в MapCardUrl — то есть при клике по всей карточке
    ''' и на карте (кнопку "Подробнее" с этой же ссылкой из карточки убрали).</summary>
    Protected Function EnrichedHotelUrl(hotelUrlValue As Object) As String
        Return HotelsFormat.EnrichBigDataHotelUrl(Convert.ToString(hotelUrlValue), ResolvedCityName)
    End Function

    ''' <summary>
    ''' geo_id Яндекс Путешествий по названию города, с кэшем на час (см.
    ''' YandexTravelClient.ResolveGeoIdCached). Вызывается из Page_Load только когда среди
    ''' фильтров есть звёзды/цена (нужен сразу для живого поиска, см. ShouldUseLiveYandexSearch) —
    ''' на обычный заход без этих фильтров НЕ вызывается вовсе, чтобы не блокировать рендер
    ''' страницы живым HTTP-вызовом к Яндексу ради фичи (дозагрузка на полноэкранной карте),
    ''' которой пользуется не каждый посетитель — там вместо geo_id передаётся имя города, и
    ''' MapMove.ashx резолвит его сам, по запросу (см. MapTempJson/MapMove.ashx). При отсутствии
    ''' токена в web.config или неуспехе — 0.
    ''' </summary>
    Private Function ResolveLandingGeoId(cityName As String) As Integer
        If String.IsNullOrEmpty(cityName) Then Return 0

        Dim oauthToken As String = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
        If String.IsNullOrEmpty(oauthToken) Then Return 0
        oauthToken = New String(oauthToken.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()

        Dim affiliateClid As String = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

        Dim geoId As Integer? = YandexTravelClient.ResolveGeoIdCached(cityName, oauthToken, affiliateClid)
        Return If(geoId.HasValue, geoId.Value, 0)
    End Function

    ''' <summary>
    ''' window.temp для map-fullscreen-claude.js — точка отсчёта (центр улицы/города) и подпись
    ''' для неё на карте. partner пустой (не 'yandex'/'ostrovok') — отели здесь из локального
    ''' bigdata.dbo.Hotels, а не результат живого партнёрского поиска, отдельную цель Метрики
    ''' по клику на балуне поэтому не шлём (см. map-fullscreen-claude.js). dataSource:"bigdata" —
    ''' дозагрузка на карте (панорамирование/зум/фильтры) идёт через MapMove.ashx в локальную
    ''' bigdata (см. HotelsDb.SearchHotelsInBounds), а не в живой hotels/search Яндекса: не нужен
    ''' ни geoId, ни резолв города по имени, поэтому оба поля ниже оставлены только для обратной
    ''' совместимости формата (map-fullscreen-claude.js их для bigdata не использует — см.
    ''' canQueryMapMove). checkIn/checkOut/adults фиксированы (сегодня-завтра, ОДИН гость —
    ''' то же число, что в карточках и в партнёрской ссылке, см. StayAdults) — у лендинга нет
    ''' своих дат/гостей (это не форма поиска).
    '''
    ''' countryCode/currency заполняются только у стран Островка: по первому запрос к фиду
    ''' сужается до нужной страны (иначе bbox заставлял бы просматривать фид целиком), по
    ''' второму собираются ссылки балунов — они ведут туда же, куда карточки выдачи, и валюта
    ''' в них должна совпадать с выбранной на странице. Цены на самих метках при этом
    ''' фидовые: карта грузит их по bbox и без дат.
    '''
    ''' hideApartments — с 01.01.2027 ВСЕГДА false: лендинг показывает все типы, включая
    ''' апартаменты и квартиры, сразу, поэтому метки карты не должны скрывать их даже
    ''' при пустом выборе типа. Флаг оставлен в формате window.temp для совместимости JS;
    ''' при сдвиге/зуме карты он тоже уходит нулём, и карта показывает столько же, сколько список.
    '''
    ''' Возвращает чистый JSON (не "var temp = ...;") — используется как значение атрибута
    ''' data-temp на скрытом элементе в разметке (#mapTempData), а не инлайновым &lt;script&gt;:
    ''' map-fullscreen-claude.js сам читает этот атрибут и собирает window.temp (см. там же),
    ''' если window.temp ещё не задан — на этой странице инлайновых скриптов больше нет вовсе.
    ''' </summary>
    Protected Function MapTempJson() As String
        ' Подпись точки отсчёта на карте. Выбранное в фильтре место важнее улицы и города:
        ' карта центрируется на нём же (ResolvedLat/Lng — это effectiveLat/Lng, см.
        ' Page_Load), и подписывать метку названием улицы, когда флажок стоит на метро,
        ' значит подписывать не то место.
        Dim location As String = MapMarkerPlaceName()
        If String.IsNullOrEmpty(location) Then location = ResolvedStreetName
        If String.IsNullOrEmpty(location) Then location = ResolvedCityName

        Return "{" &
            """latitude"":" & HotelsFormat.JsString(Coord(ResolvedLat)) & "," &
            """longitude"":" & HotelsFormat.JsString(Coord(ResolvedLng)) & "," &
            """location"":" & HotelsFormat.JsString(location) & "," &
            """partner"":" & HotelsFormat.JsString("") & "," &
            """dataSource"":" & HotelsFormat.JsString(If(UsesOstrovokFeed(), "ostrovok", "bigdata")) & "," &
            """countryCode"":" & HotelsFormat.JsString(If(UsesOstrovokFeed(), OstrovokCountryCode(), "")) & "," &
            """currency"":" & HotelsFormat.JsString(If(UsesOstrovokFeed(), SelectedOstrovokCurrency(), "")) & "," &
            """hideApartments"":false," &
            """feedCurrency"":" & HotelsFormat.JsString(If(UsesOstrovokFeed(), FeedCurrencyFilter(), "")) & "," &
            """geoId"":" & LandingGeoId.ToString(CultureInfo.InvariantCulture) & "," &
            """ownHotelPage"":" & If(UsesOwnHotelPageLinks(), "true", "false") & "," &
            """cityName"":" & HotelsFormat.JsString(ResolvedCityName) & "," &
            """checkIn"":" & HotelsFormat.JsString(DateTime.Today.ToString("yyyy-MM-dd")) & "," &
            """checkOut"":" & HotelsFormat.JsString(DateTime.Today.AddDays(1).ToString("yyyy-MM-dd")) & "," &
            """adults"":1," &
            """accommTypeOptions"":" & HotelsFormat.BigDataAccommTypeOptionsJson(AvailableTypes) & "," &
            """flagOptions"":" & HotelsFormat.BigDataAmenityOptionsJson() &
            StreetBoundsJsonPart() &
            "}"
    End Function

    ''' <summary>
    ''' ",""streetBounds"":[юг,север,запад,восток]" для window.temp — рамка улицы на карте
    ''' (street.json_response → boundingbox, см. HotelsDb.GetStreetBoundingBox). Скрипт карты
    ''' рисует по ней прямоугольник при открытии (см. addStreetBounds в
    ''' map-fullscreen-claude.js).
    '''
    ''' "" — на лендинге города, вокзала и метро (улицы нет) и у тех улиц, где boundingbox в
    ''' json_response не заполнен: тогда этого поля в window.temp просто не будет, и карта
    ''' откроется как раньше.
    ''' </summary>
    Private Function StreetBoundsJsonPart() As String
        If ResolvedStreetId <= 0 Then
            Return ""
        End If

        ' Выбрано метро, район или пляж — карта теперь про них, и рамка улицы на ней
        ' только сбивала бы: выдача собрана вокруг другой точки (см. ShowDistanceLine
        ' с тем же поводом).
        If SelectedMetroStation IsNot Nothing OrElse SelectedDistrict IsNot Nothing OrElse
           SelectedBeach IsNot Nothing Then
            Return ""
        End If

        Dim box As Double() = HotelsDb.GetStreetBoundingBox(ResolvedStreetId)
        If box Is Nothing OrElse box.Length <> 4 Then
            Return ""
        End If

        Return ",""streetBounds"":[" &
            box(0).ToString(CultureInfo.InvariantCulture) & "," &
            box(1).ToString(CultureInfo.InvariantCulture) & "," &
            box(2).ToString(CultureInfo.InvariantCulture) & "," &
            box(3).ToString(CultureInfo.InvariantCulture) & "]"
    End Function

    ''' <summary>
    ''' Звёзды карточки или значок «без звёзд» у жилья без категории — см.
    ''' HotelsFormat.StarsCell.
    ''' </summary>
    Protected Function StarsCell(value As Object) As String
        Return HotelsFormat.StarsCell(value)
    End Function

    ''' <summary>Адрес гостиницы в карточке — без названия страны и региона, см.
    ''' HotelsFormat.FormatHotelAddress. Страну функция убирает сверкой с названием из
    ''' справочника, поэтому передаём ResolvedCountryName — страну города этой страницы.</summary>
    Protected Function FormatAddress(addressValue As Object) As String
        Return HotelsFormat.FormatHotelAddress(Convert.ToString(addressValue), ResolvedCountryName)
    End Function

    ''' <summary>
    ''' Строка адреса в карточке — только город гостиницы, без улицы и дома (просил
    ''' владелец). Полный адрес в списке не читают: человек выбирает по названию, цене и
    ''' расстоянию до центра, а адрес смотрит уже в карточке гостиницы.
    '''
    ''' Откуда берём город, по порядку:
    '''   1. Отдельное поле BigDataHotel.City — заполняется у фида Островка (region_name).
    '''   2. Кусок адреса, совпавший с городом этой страницы. Формат у источников разный:
    '''      bigdata.dbo.Hotels пишет город первым («Москва, Чистопрудный бульвар, 11с1»), а
    '''      фид Островка — последним («3-й микрорайон, 214 здание, Актау»). Совпадение с
    '''      ResolvedCityName работает в обоих случаях и не зависит от порядка.
    '''   3. Первый кусок адреса — так выглядит bigdata-адрес у гостиницы из СОСЕДНЕГО города,
    '''      которого на странице нет (там сверка из пункта 2 не сработает).
    '''   4. Сам адрес целиком — пустая строка на месте адреса хуже длинной.
    '''
    ''' Прежняя чистка (FormatHotelAddress) применяется до разбора: она уже выбрасывает
    ''' область, район и страну.
    ''' </summary>
    ''' <summary>
    ''' Строка адреса в карточке лендинга — полный адрес гостиницы (решение владельца
    ''' 22.12.2026: вместо города). Та же FormatAddress, что в карточке живого поиска:
    ''' «Санкт-Петербург, Батайский переулок, 3». Адреса нет — показываем город (City),
    ''' как раньше: пустая строка на месте адреса хуже.
    ''' </summary>
    Protected Function CardAddress(cityValue As Object, addressValue As Object) As String
        Dim address As String = FormatAddress(addressValue)

        If address.Length > 0 Then
            Return address
        End If

        Return Convert.ToString(cityValue).Trim()
    End Function
    Protected Function CardCity(cityValue As Object, addressValue As Object) As String
        Dim city As String = Convert.ToString(cityValue).Trim()

        If city.Length > 0 Then
            Return city
        End If

        Dim address As String = FormatAddress(addressValue)

        If String.IsNullOrEmpty(address) Then
            Return ""
        End If

        Dim parts As String() = address.Split(","c)

        For Each rawPart As String In parts
            Dim part As String = rawPart.Trim()

            If part.Length = 0 Then
                Continue For
            End If

            If String.Equals(StripCityPrefix(part), StripCityPrefix(ResolvedCityName), StringComparison.OrdinalIgnoreCase) Then
                Return part
            End If
        Next

        Dim first As String = parts(0).Trim()

        Return If(first.Length > 0, first, address)
    End Function

    ''' <summary>Убирает «г.» и «город» перед названием: «г. Москва» и «Москва» — один город.</summary>
    Private Shared Function StripCityPrefix(value As String) As String
        Dim text As String = Convert.ToString(value).Trim()

        For Each prefix As String In {"город ", "г. ", "г ", "гор. "}
            If text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then
                Return text.Substring(prefix.Length).Trim()
            End If
        Next

        Return text
    End Function

    Protected Function FormatRating(value As Object) As String
        Return HotelsFormat.FormatRating(value)
    End Function
    ''' <summary>
    ''' Подпись к оценке в карточке лендинга — как на присланном владельцем образце
    ''' (22.12.2026): «Потрясающе · 1 393 отзыва». Слово — из оценки, число отзывов — из
    ''' TotalReviewCount. Чего-то одного нет — остаётся второе; нет ничего — пусто.
    ''' </summary>
    Protected Function RatingCaption(ratingValue As Object, reviewCountValue As Object) As String
        Dim word As String = ""
        Dim rating As Double

        If ratingValue IsNot Nothing AndAlso Not Convert.IsDBNull(ratingValue) AndAlso
           Double.TryParse(Convert.ToString(ratingValue, CultureInfo.InvariantCulture),
                           NumberStyles.Float, CultureInfo.InvariantCulture, rating) Then
            If rating > 0 Then
                word = RatingWord(rating)
            End If
        End If

        ' В bigdata.dbo.Hotels колонка total_review_count сейчас везде 0 (проверено 22.12.2026:
        ' 83 422 гостиницы, ни у одной > 0), поэтому «0 отзывов» не показываем — только слово.
        Dim reviews As String = ""
        Dim reviewCount As Integer
        If reviewCountValue IsNot Nothing AndAlso Not Convert.IsDBNull(reviewCountValue) AndAlso
           Integer.TryParse(Convert.ToString(reviewCountValue, CultureInfo.InvariantCulture), reviewCount) AndAlso
           reviewCount > 0 Then
            reviews = FormatReviewCount(reviewCount)
        End If

        If word.Length = 0 Then Return reviews
        If reviews.Length = 0 Then Return word
        Return word & " · " & reviews
    End Function

    ''' <summary>
    ''' CSS-класс тона подписи к оценке (Превосходно/Приемлемо и т.д.) — цвет по
    ''' ступени как у звёзд в карточке. Границы те же, что у RatingWord. Нужен, чтобы
    ''' выделить словесную оценку в карточке (решение владельца 30.12.2026).
    ''' </summary>
    ''' <summary>
    ''' CSS-класс плашки рейтинга. 0.0 в базе — отсутствие оценки: помечаем na, как
    ''' и Nothing, чтобы карточка выглядела так же, как у отеля без рейтинга.
    ''' </summary>
    Protected Function RatingPillClass(value As Object) As String
        If value Is Nothing OrElse Convert.IsDBNull(value) Then Return "rating-pill na"
        Dim rating As Double
        If Double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                           NumberStyles.Float, CultureInfo.InvariantCulture, rating) AndAlso rating > 0 Then
            Return "rating-pill"
        End If
        Return "rating-pill na"
    End Function

    Protected Function RatingCaptionClass(value As Object) As String
        Dim rating As Double
        If value IsNot Nothing AndAlso Not Convert.IsDBNull(value) AndAlso
           Double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                           NumberStyles.Float, CultureInfo.InvariantCulture, rating) Then
            If rating >= 4.8 Then Return "rating-word--best"
            If rating >= 4.5 Then Return "rating-word--great"
            If rating >= 4.0 Then Return "rating-word--excellent"
            If rating >= 3.5 Then Return "rating-word--verygood"
            If rating >= 3.0 Then Return "rating-word--good"
            If rating >= 2.0 Then Return "rating-word--fair"
        End If

        Return "rating-word--ok"
    End Function
    ''' <summary>Слово к оценке по пятибалльной шкале — как в образце владельца.</summary>
    Private Function RatingWord(rating As Double) As String
        If rating >= 4.8 Then Return "Превосходно"
        If rating >= 4.5 Then Return "Потрясающе"
        If rating >= 4.0 Then Return "Великолепно"
        If rating >= 3.5 Then Return "Очень хорошо"
        If rating >= 3.0 Then Return "Хорошо"
        If rating >= 2.0 Then Return "Неплохо"
        Return "Приемлемо"
    End Function

    Protected Function FormatYandexPrice(priceValue As Object, currencyValue As Object) As String
        Return HotelsFormat.FormatYandexPrice(priceValue, currencyValue)
    End Function

    ' Строка "N мин. пешк. до <улицы>" в карточке — только когда поиск идёт по конкретной
    ' улице (ResolvedStreetName), иначе расстояние до "города"/безымянной "локации" слишком
    ' неточное, чтобы его показывать.
    '
    ' Выбранные в фильтре метро, район или пляж эту строку убирают: человек сам сменил
    ' точку отсчёта, выдача уже собрана вокруг неё, и расстояние до неё показывает
    ' FormatCenterDistance (см. TryGetReferencePoint). Две плашки расстояния подряд —
    ' "130 м до метро Комсомольская" и "2 мин. пешк. до улицы" — в карточке не помещаются
    ' и спорят друг с другом: улица здесь уже не ориентир, а всего лишь адрес страницы.
    Protected Function ShowDistanceLine(distanceKmValue As Object) As Boolean
        If SelectedMetroStation IsNot Nothing OrElse SelectedDistrict IsNot Nothing OrElse
           SelectedBeach IsNot Nothing Then
            Return False
        End If

        Return Not String.IsNullOrEmpty(ResolvedStreetName) AndAlso distanceKmValue IsNot Nothing
    End Function

    Protected Function FormatDistanceLine(distanceKmValue As Object) As String
        ' 30.12.2026: на всех лендингах в карточке только расстояние — «427 м» / «1,2 км»,
        ' без названия улицы и без времени пешком. Раньше так было только на /street/.
        Return HotelsFormat.FormatDistance(distanceKmValue)
    End Function

    ''' <summary>
    ''' Выбранные человеком даты заезда и выезда — параметры checkin/checkout в адресе, в том
    ''' же формате yyyy-MM-dd и под теми же именами, что у формы поиска.
    '''
    ''' Откуда они берутся. На странице гостиницы человек выбирает даты в календаре, они
    ''' запоминаются (hotel-booking.js), и при возврате на лендинг landing.js дописывает их в
    ''' адрес. То есть выбор переживает переход и не теряется по кнопке "назад".
    '''
    ''' Зачем это серверу. Цены в фиде bigdata к датам не привязаны — это просто "от стольки".
    ''' Цену именно на выбранные даты знает только живой поиск партнёра, поэтому выбранные
    ''' даты включают живую ветку (см. ShouldUseLiveYandexSearch) и уходят в hotels/search.
    '''
    ''' Nothing — дат в адресе нет или они не разбираются. Проверки намеренно строгие: заезд
    ''' не в прошлом, выезд строго позже заезда. Кривой интервал партнёр всё равно отвергнет,
    ''' а на нашей стороне он молча испортил бы выдачу.
    ''' </summary>
    Private Function SelectedCheckInDate() As Date?
        ' ?action=online — всегда сегодня-завтра, 1 взрослый, 0 детей, один номер
        ' (решение владельца 29.12.2026): даты из адреса игнорируем.
        If IsOnlineActionRequest() Then
            Return DateTime.Today
        End If

        Dim parsed As Date
        If Not Date.TryParseExact(Q("checkin"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, parsed) Then
            Return Nothing
        End If
        If parsed < DateTime.Today Then
            Return Nothing
        End If
        Return parsed
    End Function

    Private Function SelectedCheckOutDate() As Date?
        If IsOnlineActionRequest() Then
            Return DateTime.Today.AddDays(1)
        End If

        Dim checkIn As Date? = SelectedCheckInDate()
        If Not checkIn.HasValue Then
            Return Nothing
        End If

        Dim parsed As Date
        If Not Date.TryParseExact(Q("checkout"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, parsed) Then
            Return Nothing
        End If
        If parsed <= checkIn.Value Then
            Return Nothing
        End If
        Return parsed
    End Function

    ''' <summary>Обе даты разобрались и согласованы — значит, человек их действительно
    ''' выбирал, и выдачу нужно считать на них.</summary>
    Protected Function HasSelectedStayDates() As Boolean
        Return SelectedCheckInDate().HasValue AndAlso SelectedCheckOutDate().HasValue
    End Function

    ''' <summary>
    ''' Сколько гостей — параметр adults в адресе. Диапазон тот же, что в попапе гостей формы
    ''' поиска. Нет или вне диапазона — StayAdults, то есть прежнее поведение.
    ''' </summary>
    Private Function SelectedAdults() As Integer
        If IsOnlineActionRequest() Then
            Return 1
        End If

        Dim parsed As Integer
        If Not Integer.TryParse(Q("adults"), parsed) Then
            Return StayAdults
        End If
        If parsed < 1 OrElse parsed > 30 Then
            Return StayAdults
        End If
        Return parsed
    End Function

    ''' <summary>Ночей в выбранном интервале — для подписи у цены (StayTermsLine).</summary>
    Private Function SelectedNights() As Integer
        Dim checkIn As Date? = SelectedCheckInDate()
        Dim checkOut As Date? = SelectedCheckOutDate()
        If Not checkIn.HasValue OrElse Not checkOut.HasValue Then
            Return StayNights
        End If
        Return CInt((checkOut.Value - checkIn.Value).TotalDays)
    End Function

    ''' <summary>
    ''' Подпись рядом с ценой: на сколько ночей и на скольких взрослых эта цена. Если человек
    ''' выбрал свои даты и число гостей, подпись считается по ним — иначе она обещала бы одно,
    ''' а цена была бы за другое.
    ''' </summary>
    Protected Function StayTermsLine() As String
        Return HotelsFormat.FormatNights(SelectedNights()) & ", " & HotelsFormat.FormatAdults(SelectedAdults())
    End Function

    ''' <summary>
    ''' Ориентир, до которого в карточке считается расстояние: выбранные метро, район или
    ''' пляж, а если фильтр места не выбран — центр города. Порядок тот же, что и при
    ''' переносе точки поиска (пляж проверяется последним и побеждает, см. Page_Load), чтобы
    ''' подпись называла именно то место, вокруг которого собрана выдача.
    ''' </summary>
    ''' <summary>
    ''' Название места для подписи метки на карте (temp.location, см. MapTempJson).
    '''
    ''' Что было: подпись бралась только из выбранного фильтром места, а на лендинге объекта
    ''' — музея, вокзала, ЗАГСа, экспоцентра — проваливалась в название улицы, которого там
    ''' нет, и дальше в название города. Метка при этом стояла на координатах объекта. То
    ''' есть на /moskva/1/expo/galereya-pop-off-art/7514 красная метка указывала на галерею,
    ''' а подписана была "Москва".
    '''
    ''' Имена объектов берутся из TryGetReferencePoint — там этот разбор уже написан на все
    ''' два десятка типов, и дублировать его вторым списком значило бы завести место, где они
    ''' однажды разойдутся. Но три его ветки сюда не годятся: та функция собирает подпись для
    ''' строки "1,2 км до ...", то есть в родительном падеже — "вокзала Ленинградский",
    ''' "района Арбат", "центра". Для подписи метки это читается как ошибка, поэтому вокзал и
    ''' район разобраны здесь отдельно, в именительном, а городской лендинг отдан запасной
    ''' ветке MapTempJson, которая подставит название города.
    '''
    ''' Ветки выбранного фильтра (пляж/район/метро) в TryGetReferencePoint тоже в родительном,
    ''' но до них дело не доходит: они срабатывают ровно тогда, когда непусто
    ''' SelectedPlaceLabel(), а это первая проверка здесь.
    ''' </summary>
    Private Function MapMarkerPlaceName() As String
        Dim selected As String = SelectedPlaceLabel()
        If Not String.IsNullOrEmpty(selected) Then
            Return selected
        End If

        ' Городской лендинг: название города подставит MapTempJson своей запасной веткой.
        If IsPlainCityLanding() Then
            Return ""
        End If

        If ResolvedVokId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVokName) Then
            Return ResolvedVokName
        End If

        If ResolvedDistrictId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedDistrictName) Then
            Return DistrictNominativeText(ResolvedDistrictName)
        End If

        Dim refLat As Double = 0
        Dim refLng As Double = 0
        Dim refLabel As String = ""
        If TryGetReferencePoint(refLat, refLng, refLabel) Then
            Return refLabel
        End If

        ' Лендинг улицы — TryGetReferencePoint там возвращает False. Название улицы подставит
        ' MapTempJson.
        Return ""
    End Function

    ''' <summary>
    ''' Творительный падеж названия театра — для "Гостиницы рядом с ...".
    '''
    ''' Колонка name_tvor, если она у таблицы есть и заполнена. Нет — собираем сами:
    ''' "театром Современник". Родовое слово стоит в творительном, а название после него
    ''' остаётся в именительном законно, в какой бы форме его ни записал справочник.
    '''
    ''' Если слово "театр" уже есть в самом названии ("Большой театр", "Театр Романа
    ''' Виктюка"), не собираем ничего и возвращаем "": иначе вышло бы "рядом с театром
    ''' Большой театр". Заголовок тогда уходит в запасную форму с двоеточием — "Гостиницы
    ''' рядом: Большой театр" (см. BuildPlaceTitleBase), и она грамотна при любом названии.
    '''
    ''' Ровно эту развилку делала и прежняя страница (csstest_2: case when
    ''' lower(theaters.name) not like '%театр%' then 'театром ' + theaters.name else
    ''' theaters.name end), но её вторая ветка давала "Отели рядом c Большой театр" —
    ''' здесь она исправлена.
    ''' </summary>
    Private Function TheaterNameInstrumental() As String
        If Not String.IsNullOrEmpty(ResolvedTheaterNameInstr) Then
            Return ResolvedTheaterNameInstr
        End If
        If String.IsNullOrEmpty(ResolvedTheaterName) Then
            Return ""
        End If
        If ResolvedTheaterName.IndexOf("театр", StringComparison.OrdinalIgnoreCase) >= 0 Then
            Return ""
        End If
        Return "театром " & ResolvedTheaterName
    End Function

    Private Function TryGetReferencePoint(ByRef refLat As Double, ByRef refLng As Double, ByRef label As String) As Boolean
        If SelectedBeach IsNot Nothing AndAlso (SelectedBeach.Latitude <> 0 OrElse SelectedBeach.Longitude <> 0) Then
            refLat = SelectedBeach.Latitude
            refLng = SelectedBeach.Longitude
            label = "пляжа " & SelectedBeach.BeachName
            Return True
        End If
        If SelectedDistrict IsNot Nothing AndAlso (SelectedDistrict.Latitude <> 0 OrElse SelectedDistrict.Longitude <> 0) Then
            refLat = SelectedDistrict.Latitude
            refLng = SelectedDistrict.Longitude
            label = DistrictGenitiveText(SelectedDistrict.AreaName)
            Return True
        End If
        If SelectedMetroStation IsNot Nothing AndAlso
           (SelectedMetroStation.Latitude <> 0 OrElse SelectedMetroStation.Longitude <> 0) Then
            refLat = SelectedMetroStation.Latitude
            refLng = SelectedMetroStation.Longitude
            label = "метро " & SelectedMetroStation.StationName
            Return True
        End If

        ' Дальше — лендинги конкретных объектов: вокзал, аэропорт, научный центр, музей,
        ' станция метро. У каждого ориентир — он сам. До этих правок такие страницы проваливались в
        ' "до центра города": расстояние до улицы там не показывается (ShowDistanceLine
        ' требует ResolvedStreetName, которого тут нет), а ветки выше ловят только объект,
        ' выбранный фильтром, — не тот, про который вся страница. Выходило, что страница
        ' вокзала обещала в карточке расстояние до центра города, хотя человек пришёл на неё
        ' ровно за "сколько идти от вокзала".
        '
        ' Координаты во всех трёх ветках берутся из ResolvedLat/ResolvedLng — на лендинге
        ' объекта это и есть точка поиска (coords из соответствующей Get*CoordinatesWithCity).
        ' Сдвинуть её могут только фильтры метро, района и пляжа, а они разобраны ветками
        ' выше и сюда не доходят. Сами ветки взаимоисключающие: в адресе не бывает сразу
        ' vok_id и metro_id.
        If ResolvedVokId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVokName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = VokDistanceLabel()
            Return True
        End If

        If ResolvedScienceId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedScienceName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedScienceName
            Return True
        End If

        If ResolvedMuseumId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMuseumName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedMuseumName
            Return True
        End If

        If ResolvedHospitalId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedHospitalName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedHospitalName
            Return True
        End If

        If ResolvedMallId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMallName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedMallName
            Return True
        End If

        If ResolvedHallId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedHallName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedHallName
            Return True
        End If

        If ResolvedAgencyId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedAgencyName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedAgencyName
            Return True
        End If

        If ResolvedEduId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedEduName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedEduName
            Return True
        End If

        If ResolvedStationId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedStationName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedStationName
            Return True
        End If

        If ResolvedVoenkomatId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVoenkomatName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedVoenkomatName
            Return True
        End If

        If ResolvedComplexId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedComplexName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedComplexName
            Return True
        End If

        If ResolvedBathhouseId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedBathhouseName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedBathhouseName
            Return True
        End If

        If ResolvedCourtId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedCourtName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedCourtName
            Return True
        End If

        If ResolvedRestaurantId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedRestaurantName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedRestaurantName
            Return True
        End If

        If ResolvedChurchId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedChurchName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedChurchName
            Return True
        End If

        If ResolvedZagsId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedZagsName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedZagsName
            Return True
        End If

        If ResolvedBeachId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedBeachName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedBeachName
            Return True
        End If

        If ResolvedExpoId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedExpoName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedExpoName
            Return True
        End If

        If ResolvedStadiumId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedStadiumName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedStadiumName
            Return True
        End If

        If ResolvedTheaterId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedTheaterName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedTheaterName
            Return True
        End If

        If ResolvedNightClubId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedNightClubName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedNightClubName
            Return True
        End If

        If ResolvedEmbassyId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedEmbassyName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedEmbassyName
            Return True
        End If

        If ResolvedZooId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedZooName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedZooName
            Return True
        End If

        If ResolvedFsinId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedFsinName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedFsinName
            Return True
        End If

        If ResolvedFactoryId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedFactoryName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedFactoryName
            Return True
        End If

        If ResolvedMfcId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMfcName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedMfcName
            Return True
        End If

        If ResolvedMosqueId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMosqueName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedMosqueName
            Return True
        End If

        If ResolvedParkId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedParkName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedParkName
            Return True
        End If

        If ResolvedAquaParkId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedAquaParkName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = ResolvedAquaParkName
            Return True
        End If

        ' Подпись с родовым словом — как у фильтра "Районы" ниже ("района Арбат"): без него
        ' в строке расстояния осталось бы "1,2 км до Арбат".
        If ResolvedDistrictId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedDistrictName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = DistrictGenitiveText(ResolvedDistrictName)
            Return True
        End If

        If ResolvedMetroId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMetroName) AndAlso
           (ResolvedLat <> 0 OrElse ResolvedLng <> 0) Then
            refLat = ResolvedLat
            refLng = ResolvedLng
            label = "метро " & ResolvedMetroName
            Return True
        End If

        ' Лендинг улицы: расстояние до центра города не пишем совсем. В той же строке
        ' карточки уже стоит расстояние до самой улицы (ShowDistanceLine/FormatDistanceLine),
        ' а страница — про улицу, и "до центра" там лишняя вторая цифра. Выбранные метро,
        ' район или пляж выше этого не отменяют: они точнее улицы и остаются.
        If ResolvedStreetId > 0 Then
            Return False
        End If

        If Not HasCityCenter Then
            Return False
        End If

        refLat = CityCenterLat
        refLng = CityCenterLng
        label = "центра"
        Return True
    End Function

    ''' <summary>
    ''' Расстояние от отеля до ориентира (для карточки лендинга). 30.12.2026: показываем
    ''' ТОЛЬКО число — "700 м", "2,3 км", — без "до метро Арбатская"/"до центра": так
    ''' просил владелец для всех лендингов. Ориентир по-прежнему определяется (центр,
    ''' выбранные фильтром метро/район/пляж или объект страницы) — от него считается км.
    ''' "" — если ориентир неизвестен или у отеля нет координат; в разметке пустая подпись
    ''' просто не показывается.
    ''' </summary>
    ''' <summary>Готовая разметка центральной плашки расстояния; пустое значение не выводится вовсе.</summary>
    ''' <summary>
    ''' Подпись места в карточке городской выдачи: вместо расстояния до центра
    ''' («2,3 км») показываем ближайшую станцию метро («🚇 Маяковская · 450 м»).
    ''' Считаем по Haversine до станций AvailableMetroStations, без новых запросов;
    ''' МЦД/МЦК/монорельс не считаем метро. Без координат/станций/на точечном
    ''' лендинге — прежний CenterDistanceHtml. Если в городской выдаче явно выбран
    ''' фильтр метро, тоже оставляем расстояние до выбранной станции: оно и есть
    ''' ориентир фильтра.
    ''' </summary>
    Protected Function CityCardLocationHtml(latValue As Object, lngValue As Object) As String
        If Not IsPlainCityLanding() OrElse SelectedMetroStation IsNot Nothing Then
            Return CenterDistanceHtml(latValue, lngValue)
        End If
        If AvailableMetroStations Is Nothing OrElse AvailableMetroStations.Count = 0 Then
            Return CenterDistanceHtml(latValue, lngValue)
        End If

        Dim lat As Double
        Dim lng As Double
        Try
            lat = Convert.ToDouble(latValue, CultureInfo.InvariantCulture)
            lng = Convert.ToDouble(lngValue, CultureInfo.InvariantCulture)
        Catch
            Return CenterDistanceHtml(latValue, lngValue)
        End Try
        If lat = 0 AndAlso lng = 0 Then Return CenterDistanceHtml(latValue, lngValue)

        Dim bestKm As Double = -1
        Dim bestName As String = ""
        For Each station As HotelsDb.MetroStation In AvailableMetroStations
            If Not IsMetroInterchangeLine(station) Then Continue For
            If station.Latitude = 0 AndAlso station.Longitude = 0 Then Continue For
            Dim km As Double = HotelsDb.HaversineDistanceKm(station.Latitude, station.Longitude, lat, lng)
            If bestKm < 0 OrElse km < bestKm Then
                bestKm = km
                bestName = station.StationName
            End If
        Next
        If bestKm < 0 OrElse String.IsNullOrEmpty(bestName) Then Return CenterDistanceHtml(latValue, lngValue)

        bestName = MetroStationNameWithoutLineSuffix(bestName)
        Return "<span class=""center-distance center-distance-metro"">🚇 " & H(bestName) & " · " &
               H(HotelsFormat.FormatDistance(bestKm)) & "</span>"
    End Function
    Protected Function CenterDistanceHtml(latValue As Object, lngValue As Object) As String
        Dim kmValue As Double? = CenterDistanceKm(latValue, lngValue)
        If Not kmValue.HasValue Then Return ""
        Dim text As String = HotelsFormat.FormatDistance(kmValue.Value)
        Dim walkClass As String = ""
        If kmValue.Value <= WalkingZoneKm Then
            ' Оценка по прямой: 13 минут на километр (середина диапазона 12–13 из
            ' SEO-аудита). Это не маршрут, поэтому подписано «~».
            Dim minutes As Integer = Math.Max(1, CInt(Math.Round(kmValue.Value * 13.0, MidpointRounding.AwayFromZero)))
            text &= " (~" & minutes.ToString(CultureInfo.InvariantCulture) & " мин пешком)"
            walkClass = " center-distance-walk"
        End If
        Return "<span class=""center-distance" & walkClass & """>" & H(text) & "</span>"
    End Function

    Protected Function FormatCenterDistance(latValue As Object, lngValue As Object) As String
        Dim kmValue As Double? = CenterDistanceKm(latValue, lngValue)
        If Not kmValue.HasValue Then Return ""
        Return HotelsFormat.FormatDistance(kmValue.Value)
    End Function

    ''' <summary>Расстояние до ориентира страницы в километрах (Haversine). Для ветки — до ближайшей станции этой линии.</summary>
    Private Const WalkingZoneKm As Double = 1.5
    Private WalkZoneDividerIndex As Integer = -1

    ''' <summary>
    ''' Запоминает индекс последней карточки в зоне пешей доступности (<=1.5 км) для
    ''' разделителя после неё. Только когда список реально идёт от ближних к дальним;
    ''' при сортировке по цене «зоны» нет, разделитель не ставится.
    ''' </summary>
    Private Sub SetWalkZoneDividerIndex(distances As IEnumerable(Of Double?))
        WalkZoneDividerIndex = -1
        If Not String.Equals(CurrentSortKey(), "distance", StringComparison.OrdinalIgnoreCase) Then Return

        Dim idx As Integer = 0
        Dim lastWalkable As Integer = -1
        For Each distanceKm As Double? In distances
            If distanceKm.HasValue AndAlso distanceKm.Value <= WalkingZoneKm Then lastWalkable = idx
            idx += 1
        Next
        If lastWalkable >= 0 AndAlso lastWalkable < idx - 1 Then WalkZoneDividerIndex = lastWalkable
    End Sub

    ''' <summary>HTML разделителя, если после этой карточки заканчивается пешая зона; иначе пусто.</summary>
    Protected Function WalkZoneDividerHtml(itemIndex As Integer) As String
        If itemIndex <> WalkZoneDividerIndex Then Return ""
        Return "<div class=""hotel-walk-divider"" role=""separator"" aria-label=""Дальше — более 1,5 км от ориентира""><span>Дальше — более 1,5 км от ориентира</span></div>"
    End Function
    Private Function CenterDistanceKm(latValue As Object, lngValue As Object) As Double?
        If latValue Is Nothing OrElse lngValue Is Nothing Then Return Nothing

        Dim lat As Double
        Dim lng As Double
        Try
            lat = Convert.ToDouble(latValue, CultureInfo.InvariantCulture)
            lng = Convert.ToDouble(lngValue, CultureInfo.InvariantCulture)
        Catch
            Return Nothing
        End Try
        If lat = 0 AndAlso lng = 0 Then Return Nothing

        If ResolvedVetkaId > 0 Then
            If AvailableMetroStations Is Nothing Then Return Nothing
            Dim bestKm As Double = -1
            For Each station As HotelsDb.MetroStation In AvailableMetroStations
                If station.LineId <> ResolvedVetkaId Then Continue For
                If station.Latitude = 0 AndAlso station.Longitude = 0 Then Continue For
                Dim stationKm As Double = HotelsDb.HaversineDistanceKm(station.Latitude, station.Longitude, lat, lng)
                If bestKm < 0 OrElse stationKm < bestKm Then bestKm = stationKm
            Next
            If bestKm < 0 Then Return Nothing
            Return bestKm
        End If

        Dim refLat As Double
        Dim refLng As Double
        Dim placeLabel As String = ""
        If Not TryGetReferencePoint(refLat, refLng, placeLabel) Then Return Nothing
        Return HotelsDb.HaversineDistanceKm(refLat, refLng, lat, lng)
    End Function
    ''' <summary>
    ''' Расстояние до ближайшей станции той линии, про которую страница: только "700 м"
    ''' (без "до метро Сокольники" — решение владельца 30.12.2026: только расстояние).
    '''
    ''' Станции берутся из AvailableMetroStations — они уже загружены для модалки выбора
    ''' места, отдельного запроса к базе это не стоит. Своей линией считается та, у которой
    ''' LineId совпадает с vetka_id страницы (metro.vetka_id -> vetka.vetka_id, см.
    ''' HotelsDb.GetMetroStationsForCity).
    '''
    ''' "" — у гостиницы нет координат или у линии не нашлось ни одной станции с
    ''' координатами; в разметке пустая подпись просто не показывается.
    ''' </summary>
    Private Function FormatNearestLineStationDistance(latValue As Object, lngValue As Object) As String
        Dim lat As Double
        Dim lng As Double
        Try
            lat = Convert.ToDouble(latValue, CultureInfo.InvariantCulture)
            lng = Convert.ToDouble(lngValue, CultureInfo.InvariantCulture)
        Catch
            Return ""
        End Try

        If lat = 0 AndAlso lng = 0 Then
            Return ""
        End If

        Dim bestKm As Double = -1
        Dim bestName As String = ""

        For Each station As HotelsDb.MetroStation In AvailableMetroStations
            If station.LineId <> ResolvedVetkaId Then
                Continue For
            End If
            If station.Latitude = 0 AndAlso station.Longitude = 0 Then
                Continue For
            End If

            Dim km As Double = HotelsDb.HaversineDistanceKm(station.Latitude, station.Longitude, lat, lng)
            If bestKm < 0 OrElse km < bestKm Then
                bestKm = km
                bestName = station.StationName
            End If
        Next

        If bestKm < 0 OrElse String.IsNullOrEmpty(bestName) Then
            Return ""
        End If

        Return HotelsFormat.FormatDistance(bestKm)
    End Function

    ''' <summary>
    ''' Микроразметка карточки гостиницы (schema.org/Hotel) — meta/link-теги внутрь
    ''' элемента с itemprop="item", см. HotelsFormat.HotelMicrodata.
    ''' </summary>
    Protected Function HotelMicrodata(item As Object) As String
        Return HotelsFormat.HotelMicrodata(item)
    End Function

    ''' <summary>Тип размещения строкой для data-hotel-type (BigData или YandexHotel).</summary>
    Protected Function CardHotelTypeLabel(item As Object) As String
        Dim local As BigDataHotel = TryCast(item, BigDataHotel)
        If local IsNot Nothing Then
            Return If(local.TypeHotel, "")
        End If
        Dim remote As YandexHotel = TryCast(item, YandexHotel)
        If remote IsNot Nothing Then
            Return HotelsDb.AccommTypeLabelFor(If(remote.AccommType, ""))
        End If
        Return ""
    End Function
    Protected Function FormatReviewCount(value As Object) As String
        Return HotelsFormat.FormatReviewCount(value)
    End Function

    ''' <summary>Тип номера/питание/число номеров — для карточек живой выдачи Яндекса
    ''' (rptYandexHotels, см. BindYandexFilteredResults). У YandexHotel нет Amenities
    ''' (в отличие от BigDataHotel), поэтому вместо FormatAmenitiesLine — это.</summary>
    Protected Function FormatOfferInfo(roomTypeValue As Object, mealTypeValue As Object, roomCountValue As Object) As String
        Return HotelsFormat.FormatOfferInfo(roomTypeValue, mealTypeValue, roomCountValue)
    End Function

    ''' <summary>Подпись на русском для ключа типа размещения (accomm_type) — карточки
    ''' живой выдачи Яндекса (rptYandexHotels) показывали сырой ключ ("hotel" и т.п.)
    ''' вместо перевода.</summary>
    Protected Function GetAccommTypeLabel(key As String) As String
        Return HotelsFormat.GetAccommTypeLabel(key)
    End Function

    ''' <summary>
    ''' Галерея фото карточки (несколько фото, свайп/стрелки/точки) — та же разметка и JS,
    ''' что на Search_yandex.aspx (см. HotelsFormat.RenderImageGallery).
    '''
    ''' hotelIdValue передаётся в рендерер как galleryId: выдача лендинга достаёт из
    ''' images_json только первое фото (разбор всего блоба ради восьми штук съедал половину
    ''' CPU usp_LandingHotelSearch), поэтому карточка рендерится с одним фото и пометкой
    ''' data-lazy — остальные догружает landing.js через HotelGallery.ashx при наведении,
    ''' а в мобильной галерее и при приближении карточки к экрану, уже без ограничения
    ''' по количеству (раньше здесь список резался до 5 штук).
    ''' </summary>
    ''' <summary>
    ''' 30.12.2026: отдаём src сразу и полагаемся на нативный loading="lazy" (кроме первой
    ''' приоритетной карточки). Так фото остаются в HTML без JS; прежний data-src-наблюдатель
    ''' больше не нужен для начальных карточек (остаётся для догружаемых дополнительных фото).
    ''' </summary>
    Protected Function RenderImageGallery(imageUrlsValue As Object, nameValue As Object, Optional isPriority As Boolean = False, Optional hotelIdValue As Object = Nothing) As String
        Return HotelsFormat.RenderImageGallery(imageUrlsValue, nameValue, isPriority, Convert.ToString(hotelIdValue), False)
    End Function

    ''' <summary>
    ''' Удобства отеля (bigdata) в виде готовой строки бейджей через запятую — в
    ''' предложном регистре: «Кафе, рядом парк, ресторан». Заглавная — только у первого
    ''' элемента (решение владельца 30.12.2026); у последующих первая буква строчная.
    ''' Латинские названия вроде Wi-Fi не трогаем: «wi-Fi» выглядело бы поломкой.
    ''' Показывает не больше 5, чтобы не раздувать карточку.
    ''' </summary>
    Protected Function FormatAmenitiesLine(amenitiesValue As Object) As String
        Dim amenities As List(Of String) = TryCast(amenitiesValue, List(Of String))
        If amenities Is Nothing OrElse amenities.Count = 0 Then
            Return ""
        End If

        Dim labels As New List(Of String)()
        For Each key As String In amenities
            Dim label As String = Nothing
            If HotelsDb.AmenityLabels.TryGetValue(key, label) Then
                If labels.Count = 0 Then
                    ' Первый — с заглавной (в справочнике так и записано, но гарантируем).
                    If label.Length > 0 Then
                        label = Char.ToUpperInvariant(label(0)) & label.Substring(1)
                    End If
                ElseIf label.Length > 0 AndAlso IsCyrillicUpper(label(0)) Then
                    ' Последующие — со строчной первой буквой, остальные не трогаем.
                    label = Char.ToLowerInvariant(label(0)) & label.Substring(1)
                End If

                labels.Add(label)
            End If
            If labels.Count >= 5 Then
                Exit For
            End If
        Next

        Return String.Join(", ", labels)
    End Function

    ''' <summary>Заглавная кириллическая буква (для перевода удобств в предложный регистр,
    ''' не задевая латинские Wi-Fi/SPA и прочие смешанные написания).</summary>
    Private Shared Function IsCyrillicUpper(c As Char) As Boolean
        Return Char.IsUpper(c) AndAlso ((c >= "А"c AndAlso c <= "Я"c) OrElse c = "Ё"c)
    End Function

    ' ", {район}" — если он определён для города (см. ResolvedPartAreaName), иначе "".
    ' Решение владельца 23.12.2026: если округ называется так же, как город
    ' («городской округ Анапа» при городе Анапа), хвост не дописываем — это повтор
    ' названия. Заголовок, h1, description и og/twitter-title берут хвост отсюда же
    ' (и через PartAreaNameForTitle в usp_GetLandingPageTitle), поэтому убирается везде разом.
    Protected Function AreaSuffix() As String
        Dim areaName As String = PartAreaNameForTitle()

        If areaName.Length = 0 Then
            Return ""
        End If

        Return ", " & H(areaName)
    End Function

    ''' <summary>
    ''' Название района (part_area) для заголовков и h1; пусто, если округ назван так же,
    ''' как город: «городской округ Анапа» при городе Анапа (решение владельца 23.12.2026).
    ''' Тогда в заголовке остаётся только город («…в Анапе»), без повтора.
    '''
    ''' У округа отбрасываются служебные слова «городской округ» / «муниципальный округ»
    ''' и необязательное «город» («городской округ город Волжский»), регистр и ё/е не важны.
    ''' Не совпало (Адлер — «городской округ Сочи») — округ остаётся: это не повтор.
    ''' </summary>
    Private Function PartAreaNameForTitle() As String
        ' 30.12.2026: на улично-лендингах район города (part_area) не упоминаем —
        ' ни в title/h1/description, ни в og/twitter-title. Часть запросов передаёт
        ' результат этой функции в usp_GetLandingPageTitle, часть склеивает AreaSuffix,
        ' поэтому пустого значения здесь достаточно для всех мест разом.
        If ResolvedStreetId > 0 Then
            Return ""
        End If

        If String.IsNullOrEmpty(ResolvedPartAreaName) Then
            Return ""
        End If

        If String.IsNullOrEmpty(ResolvedCityName) Then
            Return ResolvedPartAreaName
        End If

        Dim area As String = ResolvedPartAreaName.Trim()

        For Each prefix As String In {"городской округ", "муниципальный округ"}
            If area.StartsWith(prefix & " ", StringComparison.OrdinalIgnoreCase) Then
                area = area.Substring(prefix.Length).Trim()
                Exit For
            End If
        Next

        ' Встречается «городской округ город Волжский» / «… Город Биробиджан».
        If area.StartsWith("город ", StringComparison.OrdinalIgnoreCase) Then
            area = area.Substring("город ".Length).Trim()
        End If

        Dim areaNorm As String = area.ToLowerInvariant().Replace("ё", "е")
        Dim cityNorm As String = ResolvedCityName.Trim().ToLowerInvariant().Replace("ё", "е")

        If String.Equals(areaNorm, cityNorm, StringComparison.Ordinal) Then
            Return ""
        End If

        Return ResolvedPartAreaName
    End Function

    ''' <summary>
    ''' Регион через запятую для заголовка страницы города — ", Владимирская область". Пустая
    ''' строка, если дописывать не нужно.
    '''
    ''' Дописывается только тем городам, про которые ТОЧНО известно, что они не областные
    ''' центры: parts.obl_center хранит city_id центра региона (см. GetRegionalCapitalCity), и
    ''' условие здесь — центр у региона указан И это не наш город. Когда obl_center пуст, мы
    ''' знаем ничего, и регион не дописываем: иначе Москва получила бы "Гостиницы Москвы,
    ''' Москва".
    '''
    ''' Зачем вообще. Без региона у одноимённых городов заголовки совпадают слово в слово —
    ''' пятнадцать Александровок с одним и тем же title. Областному центру регион не нужен:
    ''' "Гостиницы Владимира" и так однозначно, а "Гостиницы Владимира, Владимирская область"
    ''' только съедает длину заголовка.
    '''
    ''' Это не AreaSuffix: тот дописывает РАЙОН города (part_area), а здесь регион (parts.part).
    ''' </summary>
    Private Function CityRegionSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartName) Then
            Return ""
        End If
        If ResolvedPartOblCenterCityId <= 0 Then
            Return ""
        End If
        If ResolvedPartOblCenterCityId = ResolvedCityId Then
            Return ""
        End If
        Return ", " & H(ResolvedPartName)
    End Function

    ''' <summary>
    ''' Название города для заголовка страницы города — родительный падеж из city.city_rod
    ''' ("Москвы", "Казани"). В запросе он берётся как ISNULL(city_rod, city), см.
    ''' GetCityCenter, так что при незаполненной колонке приедет именительный; пустую строку
    ''' подстраховываем здесь же — заголовок "Гостиницы " без города не нужен никому.
    ''' </summary>
    ''' <summary>
    ''' Один конкретный ТЦ, для которого SEO-аудит дал отдельную семантику: Columbus
    ''' в Москве (у метро Пражская) пользователи ищут также как «Колумбус», «ТРЦ»,
    ''' «ТЦ». Остальные торговые центры сохраняют общий шаблон.
    ''' </summary>
    Private Const ColumbusMallId As Integer = 107813

    Private Function IsColumbusMallLanding() As Boolean
        Return ResolvedMallId = ColumbusMallId
    End Function
    ''' <summary>
    ''' Все «объектные» лендинги, которым даём единый mall-стиль (цена в title,
    ''' описание, FAQ, соседние подборки): 26 типов из списка владельца + аэропорт
    ''' (vok_type=2). ЖД-вокзал уже обслуживают свои VokzalPageHeading/FAQ/nearby,
    ''' наука и ТЦ — свои ветки; город/улица/метро/ветка/район тоже отдельные.
    ''' </summary>
    Private Function IsGenericPlaceLanding() As Boolean
        Return (ResolvedVokId > 0 AndAlso ResolvedVokType = 2) OrElse
               ResolvedMuseumId > 0 OrElse ResolvedHospitalId > 0 OrElse ResolvedHallId > 0 OrElse
               ResolvedAgencyId > 0 OrElse ResolvedEduId > 0 OrElse ResolvedStationId > 0 OrElse
               ResolvedVoenkomatId > 0 OrElse ResolvedComplexId > 0 OrElse ResolvedBathhouseId > 0 OrElse
               ResolvedRestaurantId > 0 OrElse ResolvedChurchId > 0 OrElse ResolvedZagsId > 0 OrElse
               ResolvedExpoId > 0 OrElse ResolvedAquaParkId > 0 OrElse ResolvedZooId > 0 OrElse
               ResolvedFsinId > 0 OrElse ResolvedFactoryId > 0 OrElse ResolvedMfcId > 0 OrElse
               ResolvedMosqueId > 0 OrElse ResolvedParkId > 0 OrElse ResolvedNightClubId > 0 OrElse
               ResolvedTheaterId > 0 OrElse ResolvedStadiumId > 0 OrElse ResolvedCourtId > 0 OrElse
               ResolvedBeachId > 0 OrElse ResolvedEmbassyId > 0
    End Function

    Private Function PlainCityTitleName() As String
        If Not String.IsNullOrEmpty(ResolvedCityNameGenitive) Then
            Return ResolvedCityNameGenitive
        End If
        Return ResolvedCityName
    End Function

    ' Считаем один раз за запрос — GetPageTitle() зовётся несколько раз (<title>, <h1>,
    ' GetPageDescription), а сама строка не меняется между вызовами; без кэша это был бы
    ' отдельный вызов хранимой процедуры на каждое обращение.
    Private _pageTitleCache As String = Nothing
    ' База H1 объектного лендинга без цены (title получает « — от N ₽»).
    Private _genericPlaceH1Base As String = Nothing

    ' 01.01.2027: ветка «в N минутах езды» для всех точечных лендингов (улица,
    ' метро, вокзал/аэропорт, район, линия метро и все объектные категории), а также
    ' городского лендинга (от центра города), где ближайший отель далеко от геообъекта.
    ' Считается лениво, один раз на запрос, только после BindResults; при недоступности
    ' маршрутного сервиса остаётся прежний title.
    Private Class DriveTimeLandingInfo
        Public Property NearestMinutes As Integer
        Public Property UpperMinutes As Integer
        Public Property ZoneHotelCount As Integer
        Public Property FreeParkingCount As Integer
        Public Property ParkingCount As Integer
        Public Property NearestDistanceKm As Double
    End Class

    Private _driveTimeInfo As DriveTimeLandingInfo = Nothing
    Private _driveTimeChecked As Boolean = False

    ''' <summary>
    ''' Ветка «минуты на авто»: все типы лендингов, первая страница без фильтров,
    ''' вся выдача помещается на странице (чтобы цена была именно по зоне, а не по
    ''' обрезанному первому десятку). Сначала отсекаем близкие объекты по прямой — это
    ''' бесплатно; маршрут OSRM спрашиваем только там, где он вообще может дать >3,5 км.
    ''' </summary>
    Private Sub EnsureDriveTimeInfo()
        If _driveTimeChecked Then Return
        If Not HasSearched Then Return
        _driveTimeChecked = True
        _driveTimeInfo = Nothing

        If LandingYandexActive Then Return
        If String.IsNullOrEmpty(DriveTimeSubjectHtml()) Then Return
        If ResolvedHotelsFoundCount <= 0 OrElse CurrentPageNumber <> 1 Then Return
        If Not ResolvedNearestDistanceKm.HasValue OrElse ResolvedNearestDistanceKm.Value < 2.5 Then Return
        If MailPageItems Is Nothing OrElse MailPageItems.Count = 0 Then Return
        If ResolvedHotelsFoundCount > MailPageItems.Count Then Return
        ' С фильтрами у заголовка своя логика: не подменяем её «минутами».
        If Not String.IsNullOrEmpty(AppendFilterSummary("")) Then Return

        Dim estimates As List(Of DriveRouteEstimate) =
            DrivingRoutes.GetFrom(ResolvedLat, ResolvedLng, MailPageItems)
        If estimates Is Nothing OrElse estimates.Count <> MailPageItems.Count Then Return

        Dim minMinutes As Integer = Integer.MaxValue
        Dim nearestRouteDistance As Double = 0
        For i As Integer = 0 To estimates.Count - 1
            Dim estimate As DriveRouteEstimate = estimates(i)
            If estimate Is Nothing OrElse estimate.Minutes <= 0 Then Continue For
            If estimate.Minutes < minMinutes Then
                minMinutes = estimate.Minutes
                nearestRouteDistance = estimate.DistanceMeters
            ElseIf estimate.Minutes = minMinutes AndAlso
                   (nearestRouteDistance <= 0 OrElse estimate.DistanceMeters < nearestRouteDistance) Then
                nearestRouteDistance = estimate.DistanceMeters
            End If
        Next

        ' Минуты на авто теряют смысл дальше 15 минут; маршрут, а не прямая, должен
        ' подтвердить, что ближайший отель действительно дальше 3,5 км.
        If minMinutes = Integer.MaxValue OrElse minMinutes > 15 OrElse nearestRouteDistance <= 3500 Then Return

        ' Зона тех же минут: от ближайшего маршрута и ещё +5 минут, но не дальше 15.
        Dim upperMinutes As Integer = Math.Min(minMinutes + 5, 15)
        Dim info As New DriveTimeLandingInfo With {
            .NearestMinutes = minMinutes,
            .UpperMinutes = upperMinutes,
            .NearestDistanceKm = ResolvedNearestDistanceKm.Value
        }
        For i As Integer = 0 To estimates.Count - 1
            Dim estimate As DriveRouteEstimate = estimates(i)
            If estimate Is Nothing OrElse estimate.Minutes < minMinutes OrElse estimate.Minutes > upperMinutes Then Continue For
            info.ZoneHotelCount += 1
        Next
        If info.ZoneHotelCount = 0 Then Return

        ' «Бесплатная парковка у большинства» в description относится ко всей
        ' выборке (13 вариантов), а не к узкой маршрутной зоне. Иначе счётчик
        ' парковки расходится с числом вариантов на странице.
        Dim allIds As New List(Of String)()
        For Each hotel As BigDataHotel In MailPageItems
            If hotel Is Nothing Then Continue For
            If hotel.Amenities IsNot Nothing AndAlso
               hotel.Amenities.Any(Function(a) String.Equals(a, "car_park", StringComparison.OrdinalIgnoreCase) OrElse
                                             String.Equals(a, "has_parking", StringComparison.OrdinalIgnoreCase)) Then
                info.ParkingCount += 1
            End If
            If Not String.IsNullOrEmpty(hotel.HotelId) Then allIds.Add(hotel.HotelId)
        Next
        Dim freeParking As HashSet(Of String) = DrivingRoutes.GetFreeParkingHotelIds(allIds)
        For Each id As String In allIds
            If freeParking.Contains(id) Then info.FreeParkingCount += 1
        Next
        _driveTimeInfo = info
    End Sub

    ''' <summary>
    ''' Родительный падеж названия улицы для «в N минутах езды от улицы Большевиков».
    ''' Источник — street_pred («на улице Большевиков»): снимаем предлог, слово-тип
    ''' переводим в родительный, у прилагательных мужского рода -ом/-ем → -ого/-его.
    ''' </summary>
    Private Function DriveTimeStreetNameGenitive() As String
        Dim phrase As String = If(ResolvedStreetNamePred, "").Trim()
        If phrase.Length = 0 Then Return If(ResolvedStreetName, "").Trim()

        Dim low As String = phrase.ToLowerInvariant()
        If low.StartsWith("на ") OrElse low.StartsWith("во ") Then
            phrase = phrase.Substring(3)
        ElseIf low.StartsWith("в ") Then
            phrase = phrase.Substring(2)
        End If

        Dim words As String() = phrase.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
        Dim typeIndex As Integer = -1
        Dim masculineType As Boolean = False
        For i As Integer = 0 To words.Length - 1
            Dim w As String = words(i)
            Dim wl As String = w.ToLowerInvariant()
            Dim isType As Boolean = True
            Select Case wl
                Case "улице"
                    words(i) = w.Substring(0, w.Length - 1) & "ы"
                Case "переулке"
                    words(i) = w.Substring(0, w.Length - 1) & "а" : masculineType = True
                Case "проезде", "проспекте", "бульваре", "тракте", "тупике", "микрорайоне", "квартале"
                    words(i) = w.Substring(0, w.Length - 1) & "а" : masculineType = True
                Case "шоссе"
                    masculineType = True
                Case "площади", "линии", "набережной"
                    ' Родительный совпадает с предложным.
                Case "аллее"
                    words(i) = w.Substring(0, w.Length - 1) & "и"
                Case "дороге"
                    words(i) = w.Substring(0, w.Length - 1) & "и"
                Case "просеке"
                    words(i) = w.Substring(0, w.Length - 1) & "и"
                Case Else
                    isType = False
            End Select
            If isType Then
                typeIndex = i
                Exit For
            End If
        Next

        If typeIndex < 0 Then Return If(ResolvedStreetName, phrase).Trim()
        If masculineType Then
            Dim j As Integer = typeIndex - 1
            While j >= 0
                Dim w As String = words(j)
                Dim wl As String = w.ToLowerInvariant()
                If wl.EndsWith("ом") AndAlso w.Length > 2 Then
                    words(j) = w.Substring(0, w.Length - 2) & "ого"
                ElseIf wl.EndsWith("ем") AndAlso w.Length > 2 Then
                    words(j) = w.Substring(0, w.Length - 2) & "его"
                Else
                    Exit While
                End If
                j -= 1
            End While
        End If
        Return String.Join(" ", words)
    End Function

    ''' <summary>
    ''' «От чего» считаются минуты на авто — для всех типов лендингов.
    ''' Улица — свой родительный («улицы Большевиков»); метро не склоняется;
    ''' вокзал/аэропорт — свои короткие формы; остальные объектные категории —
    ''' «родительный типа + название в кавычках» («от музея «Эрмитаж»»).
    ''' Городской лендинг — от центра города. Возвращает уже HTML-безопасный текст.
    ''' </summary>
    Private Function DriveTimeSubjectHtml() As String
        If ResolvedStreetId > 0 Then
            Dim street As String = DriveTimeStreetNameGenitive()
            Return If(street.Length > 0, H(street), "")
        End If
        If ResolvedMetroId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMetroName) Then
            Return "метро " & H(MetroStationNameWithoutLineSuffix(ResolvedMetroName))
        End If
        If ResolvedVokId > 0 Then
            Dim vokzal As String = DriveTimeVokzalSubjectHtml()
            If vokzal.Length > 0 Then Return vokzal
        End If
        If ResolvedVetkaId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVetkaNamePred) Then
            Return H(ResolvedVetkaNamePred) & " линии метро"
        End If
        If ResolvedDistrictId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedDistrictName) Then
            Return H(DistrictGenitiveText(ResolvedDistrictName))
        End If
        If IsPlainCityLanding() AndAlso Not String.IsNullOrEmpty(ResolvedCityName) Then
            Dim city As String = PlainCityTitleName()
            If city.Length > 0 Then Return "центра " & H(city)
        End If

        If Not String.IsNullOrEmpty(ResolvedPlaceKindGenitive) Then
            ' Порядок тот же, что у PlaceNearPhrase/GeoPlacePhrase: у какого типа
            ' заполнены название и категория, тот и есть текущий объект.
            Dim rows As String()() = {
                New String() {ResolvedScienceName, ResolvedScienceCategory},
                New String() {ResolvedMuseumName, ResolvedMuseumCategory},
                New String() {ResolvedHospitalName, ResolvedHospitalCategory},
                New String() {ResolvedMallName, ResolvedMallCategory},
                New String() {ResolvedHallName, ResolvedHallCategory},
                New String() {ResolvedAgencyName, ResolvedAgencyCategory},
                New String() {ResolvedEduName, ResolvedEduCategory},
                New String() {ResolvedStationName, ResolvedStationCategory},
                New String() {ResolvedVoenkomatName, ResolvedVoenkomatCategory},
                New String() {ResolvedComplexName, ResolvedComplexCategory},
                New String() {ResolvedBathhouseName, ResolvedBathhouseCategory},
                New String() {ResolvedCourtName, ResolvedCourtCategory},
                New String() {ResolvedRestaurantName, ResolvedRestaurantCategory},
                New String() {ResolvedChurchName, ResolvedChurchCategory},
                New String() {ResolvedZagsName, ResolvedZagsCategory},
                New String() {ResolvedExpoName, ResolvedExpoCategory},
                New String() {ResolvedStadiumName, ResolvedStadiumCategory},
                New String() {ResolvedTheaterName, ResolvedTheaterCategory},
                New String() {ResolvedNightClubName, ResolvedNightClubCategory},
                New String() {ResolvedEmbassyName, ResolvedEmbassyCategory},
                New String() {ResolvedZooName, ResolvedZooCategory},
                New String() {ResolvedFsinName, ResolvedFsinCategory},
                New String() {ResolvedFactoryName, ResolvedFactoryCategory},
                New String() {ResolvedMfcName, ResolvedMfcCategory},
                New String() {ResolvedMosqueName, ResolvedMosqueCategory},
                New String() {ResolvedParkName, ResolvedParkCategory},
                New String() {ResolvedAquaParkName, ResolvedAquaParkCategory},
                New String() {ResolvedBeachName, ResolvedBeachCategory}
            }
            For Each row As String() In rows
                If String.IsNullOrEmpty(row(0)) Then Continue For
                Dim shortName As String = NameWithoutCategoryPrefix(row(0), row(1))
                Dim namePart As String = If(shortName.Length = 0, "", " " & QuotedPlaceName(shortName, True))
                Return H(ResolvedPlaceKindGenitive) & namePart
            Next
        End If
        Return ""
    End Function

    ''' <summary>Вокзал/аэропорт для «в N минутах езды от …».</summary>
    Private Function DriveTimeVokzalSubjectHtml() As String
        If String.IsNullOrEmpty(ResolvedVokName) Then Return ""
        Dim name As String = ResolvedVokName.Trim()

        If ResolvedVokType = 2 Then
            Dim low As String = name.ToLowerInvariant()
            If low = "аэропорты" Then Return "аэропортов"
            Dim word As String = "аэропорт"
            Dim idx As Integer = name.IndexOf(word, StringComparison.OrdinalIgnoreCase)
            If idx >= 0 Then
                Dim rest As String = name.Substring(idx + word.Length).Trim()
                ' «Пхукет Международный Аэропорт» — слово в конце, отдельного имени
                ' после него нет; такое название безопаснее оставить целиком в кавычках.
                If rest.Length = 0 Then rest = name
                Return "аэропорта " & QuotedPlaceName(rest.Trim(), True)
            End If
            Return "аэропорта " & QuotedPlaceName(name, True)
        End If
        If ResolvedVokType = 3 Then
            ' В этой таблице vok_type=3 — административные округа города.
            Return "района " & H(name)
        End If

        ' У железнодорожных вокзалов vok_back — короткое прилагательное
        ' («Киевский»), а не полное название. Склоняем его и добавляем «вокзала».
        Dim adjectiveGenitive As String = AdjectiveInGenitive(name)
        If adjectiveGenitive.Length > 0 Then Return H(adjectiveGenitive & " вокзала")
        Return H(VokDistanceLabel())
    End Function

    Private Function DriveTimeMinutePhrase(minutes As Integer) As String
        Return HotelsFormat.PluralCount(minutes, "минуте", "минутах", "минутах")
    End Function

    Private Function DriveTimeMinuteRange(lower As Integer, upper As Integer) As String
        If upper <= lower Then Return DriveTimeMinutePhrase(lower)
        Return lower.ToString(CultureInfo.InvariantCulture) & "–" &
               upper.ToString(CultureInfo.InvariantCulture) & " минутах"
    End Function

    Private Function DriveTimeParkingPhrase(info As DriveTimeLandingInfo) As String
        If info Is Nothing OrElse ResolvedHotelsFoundCount <= 0 Then Return ""
        If info.FreeParkingCount * 2 > ResolvedHotelsFoundCount Then Return "бесплатная парковка у большинства"
        If info.FreeParkingCount > 0 Then
            Return "бесплатная парковка у " & info.FreeParkingCount.ToString(CultureInfo.InvariantCulture) &
                   " из " & ResolvedHotelsFoundCount.ToString(CultureInfo.InvariantCulture)
        End If
        If info.ParkingCount * 2 > ResolvedHotelsFoundCount Then Return "парковка есть у большинства"
        If info.ParkingCount > 0 Then
            Return "парковка есть у " & info.ParkingCount.ToString(CultureInfo.InvariantCulture) &
                   " из " & ResolvedHotelsFoundCount.ToString(CultureInfo.InvariantCulture)
        End If
        Return ""
    End Function

    Private Function BuildDriveTimeTitle() As String
        EnsureDriveTimeInfo()
        If _driveTimeInfo Is Nothing Then Return ""
        Dim subjectHtml As String = DriveTimeSubjectHtml()
        If subjectHtml.Length = 0 Then Return ""
        Dim text As String = "Отели в " & DriveTimeMinutePhrase(_driveTimeInfo.NearestMinutes) &
                             " езды от " & subjectHtml
        ' Минимальная цена — по всей текущей выборке, та же, что в description,
        ' лиде и на карточках. Раньше здесь стоял минимум узкой маршрутной зоны,
        ' и на окраинных улицах title показывал 5 155 ₽ при реальных 1 968 ₽.
        If ResolvedMinPriceFound.HasValue Then
            text &= " — от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol()
        End If
        Return text
    End Function

    Private Function BuildDriveTimeH1() As String
        EnsureDriveTimeInfo()
        If _driveTimeInfo Is Nothing Then Return ""
        Dim subjectHtml As String = DriveTimeSubjectHtml()
        If subjectHtml.Length = 0 Then Return ""
        ' У городского лендинга субъект — уже «центра Москвы», город в хвосте не нужен.
        Dim cityTail As String = If(IsPlainCityLanding(), "", CityInPrepositional(True))
        Return "Гостиницы в " & DriveTimeMinutePhrase(_driveTimeInfo.NearestMinutes) &
               " езды от " & subjectHtml & cityTail
    End Function

    Private Function BuildDriveTimeDescription() As String
        EnsureDriveTimeInfo()
        If _driveTimeInfo Is Nothing Then Return ""
        Dim subjectHtml As String = DriveTimeSubjectHtml()
        If subjectHtml.Length = 0 Then Return ""
        ' Счётчик — вся выборка, ровно как «Всего найдено» на странице. Маршрутная
        ' зона остаётся только для цены title (и для расчёта ниже), а не для числа
        ' вариантов в сниппете: иначе 5 против 13.
        Dim text As String = HotelsFormat.PluralCount(ResolvedHotelsFoundCount, "вариант размещения", "варианта размещения", "вариантов размещения")
        If ResolvedStreetId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedStreetNamePred) Then
            text &= " " & H(ResolvedStreetNamePred)
        Else
            ' Для остальных категорий родительный субъект уже готов: «недалеко от
            ' музея «Эрмитаж»», «недалеко от метро Пражская» и т. п.
            text &= " недалеко от " & subjectHtml
        End If
        Dim details As New List(Of String)()
        Dim parking As String = DriveTimeParkingPhrase(_driveTimeInfo)
        If Not String.IsNullOrEmpty(parking) Then details.Add(parking)
        If ResolvedMinPriceFound.HasValue Then
            details.Add("цены от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " &
                        PriceFilterCurrencySymbol())
        End If
        If details.Count > 0 Then text &= ": " & String.Join(", ", details)
        text &= "."
        If _driveTimeInfo.NearestDistanceKm > 0 Then
            text &= " Ближайший — в " & DriveTimeMinutePhrase(_driveTimeInfo.NearestMinutes) &
                    " езды; пешеходам — " & HotelsFormat.FormatDistance(_driveTimeInfo.NearestDistanceKm) &
                    " по прямой."
        End If
        Return text
    End Function

    ''' <summary>
    ''' Заголовок теперь строит хранимая процедура usp_GetLandingPageTitle (база z217499) —
    ''' см. HotelsDb.GetLandingPageTitle. BuildPageTitleFallback ниже — тот же расчёт в VB,
    ''' как запасной вариант, если процедура ещё не создана на сервере или вызов не удался
    ''' (HotelsDb.GetLandingPageTitle возвращает "" в обоих случаях) — чтобы страница не
    ''' осталась без заголовка до момента, когда процедуру создадут.
    ''' </summary>
    Protected Function GetPageTitle() As String
        If _pageTitleCache IsNot Nothing Then
            Return _pageTitleCache
        End If

        Dim driveTimeTitle As String = BuildDriveTimeTitle()
        If driveTimeTitle.Length > 0 Then
            _pageTitleCache = driveTimeTitle
            Return _pageTitleCache
        End If

        Dim baseTitle As String
        ' 01.01.2027: <title> больше не содержит название категории объекта.
        ' Здесь — отдельная база только для title; baseTitle остаётся прежним
        ' (с категорией) для H1. Nothing — значит категория в этой ветке и так не
        ' добавлялась, title берёт baseTitle как раньше.
        Dim titleBaseWithoutCategory As String = Nothing
        If Not IsPlainCityLanding() AndAlso Not String.IsNullOrEmpty(SelectedPlaceLabel()) Then
            ' Выбран фильтр места (метро, район, пляж) — заголовок теперь про город и это
            ' место, а не про улицу, вокзал или станцию из адреса страницы: выдача собрана
            ' вокруг выбранной точки, и по ней же считаются расстояния в карточках (тот же
            ' повод, что у ShowDistanceLine и MapTempJson). Само место допишет
            ' AppendFilterSummary ниже — выходит "Гостиницы в Москве: у метро Алексеевская"
            ' вместо "Гостиницы в Сетуньском первом проезде в Москве: у метро Алексеевская".
            baseTitle = BuildCityTitleBase()
        ElseIf ResolvedVokId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVokNamePred) Then
            ' 31.12.2026: и вокзалы, и аэропорты получают живую цену в title;
            ' H1 остаётся «Гостиницы рядом с …». Старые vok.title с эмодзи не выводим.
            baseTitle = VokzalPageHeading("Отели")
            If ResolvedMinPriceFound.HasValue Then
                baseTitle &= " — от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol()
            End If
        ElseIf ResolvedVokId > 0 AndAlso Not String.IsNullOrEmpty(VokPageTitle) Then
            ' Готовый SEO-заголовок из таблицы vok (vok.title) — не пересчитываем через
            ' usp_GetLandingPageTitle/BuildPageTitleFallback, они рассчитаны на street/city.
            baseTitle = H(VokPageTitle)
        ElseIf IsPlainCityLanding() AndAlso Not String.IsNullOrEmpty(PlainCityTitleName()) Then
            ' Заголовок страницы города — "Гостиницы {города в родительном падеже}".
            '
            ' Раньше здесь брался готовый city.title из справочника. В нём руками был вписан
            ' год ("Гостиницы Москвы — лучшие цены 2026"), и в январе он становился
            ' прошлогодним во всех тысячах строк разом: переписывать их каждый год никто не
            ' станет, а поисковик показывает заголовок как есть. Поэтому заголовок теперь
            ' собирается здесь и устаревать ему нечем.
            '
            ' Падеж именно родительный: так звучит сам запрос ("гостиницы Москвы"), и так же
            ' устроен title у соседей по выдаче. Пусто или NULL — остаётся прежний путь
            ' (usp_GetLandingPageTitle, иначе BuildPageTitleFallback).
            ' 01.01.2027: единый шаблон title всех лендингов — «Отели … в городе —
            ' от N ₽». H1 города строится отдельно (BuildPlainCityH1Base) и остаётся
            ' «Гостиницы …». Регион дописываем только не-областным центрам, как раньше.
            baseTitle = "Отели" & CityInPrepositional(True) & CityRegionSuffix()
            If ResolvedMinPriceFound.HasValue Then
                baseTitle &= " — от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) &
                    " " & PriceFilterCurrencySymbol()
            End If
        ElseIf ResolvedMetroId > 0 Then
            ' У metro нет готового SEO-заголовка (в отличие от vok) и нет колонки с предложным
            ' падежом (в отличие от street) — строим заголовок прямо здесь, минуя
            ' usp_GetLandingPageTitle (она рассчитана на street/city, для metro дала бы
            ' городской заголовок без упоминания станции).
            '
            ' "Гостиницы рядом с метро Алексеевская в Москве" — решение владельца. Город в
            ' заголовке обязателен: одноимённых станций по стране полно ("Площадь Ленина"
            ' есть и в Петербурге, и в Нижнем Новгороде), и без города их заголовки
            ' совпадали бы слово в слово.
            '
            ' Падеж города не выдумывается: CityInPrepositional берёт готовую форму
            ' city.city_pred (она уже с предлогом — "в Москве"), а если её в справочнике нет,
            ' ставит "в городе Москва". Саму станцию склонять не надо: слово "метро" не
            ' склоняется, а название остаётся в именительном.
            '
            ' Района города (AreaSuffix) здесь нет намеренно, в отличие от остальных ветвей:
            ' решение владельца. Станция метро и так привязывает страницу к месту точнее,
            ' чем район, а "Гостиницы рядом с метро Алексеевская в Москве, Алексеевский"
            ' читалось как повтор.
            ' 31.12.2026: title ≠ H1 и остаётся коротким — без линии в скобках, иначе она
            ' съедает ценовую часть сниппета на длинных названиях. Линия остаётся в H1
            ' (MetroPageSubjectPlain), а из имени станции убираем дублирующий хвост
            ' «(Кольцевая)» / «(Арбатско-Покровская линия)»: «Отели у метро Краснопресненская
            ' в Москве — от 990 ₽». Минимальная цена — по всей текущей выборке.
            ' 01.01.2027: единый шаблон title — «Отели рядом с … в городе — от N ₽»,
            ' поэтому здесь тоже «рядом с метро», а не отдельное «у метро».
            baseTitle = "Отели рядом с метро " & H(MetroStationNameWithoutLineSuffix(ResolvedMetroName)) &
                        CityInPrepositional(True)
            If ResolvedMinPriceFound.HasValue Then
                baseTitle &= " — от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) &
                             " " & PriceFilterCurrencySymbol()
            End If
        ElseIf ResolvedScienceId > 0 Then
            ' У science, как и у metro, нет ни готового SEO-заголовка (в отличие от vok), ни
            ' колонки с предложным падежом (в отличие от street) — собираем здесь, минуя
            ' usp_GetLandingPageTitle: она рассчитана на street/city и вернула бы городской
            ' заголовок, в котором самого научного центра нет.
            ' Плюс категория объекта из справочника — та же, по которой фильтрует
            ' каталог Science.aspx: без неё заголовок — одно название, по которому в выдаче
            ' не понять, о чём страница.
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedScienceName, ResolvedScienceNameInstr,
                                                        ResolvedScienceCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedScienceName, ResolvedScienceNameInstr)
            _genericPlaceH1Base = baseTitle
        ElseIf ResolvedMuseumId > 0 Then
            ' Та же причина, что у science: ни готового SEO-заголовка, ни предложного падежа
            ' в таблице нет, поэтому usp_GetLandingPageTitle тут не спрашивается.
            ' Категория объекта добавляется к названию: в одной таблице лежат разные
            ' по сути места, и категория — единственное, что их различает в заголовке.
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedMuseumName, ResolvedMuseumNameInstr,
                                                        ResolvedMuseumCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedMuseumName, ResolvedMuseumNameInstr)
        ElseIf ResolvedHospitalId > 0 Then
            ' То же, что у музея, плюс категория объекта из справочника (json_ таблицы
            ' clinical_hospitals — та же, что уже стоит в сниппете этой страницы). В одной
            ' таблице лежат и городские клинические больницы, и роддома, и диспансеры, и по
            ' одному названию вида «ГКБ № 52» в выдаче не понять, о чём страница. Категория
            ' склоняется вместе с названием (CategoryInInstrumental), а если она уже есть в
            ' самом названии — выбрасывается, чтобы не выходило «больницей (больницей)».
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedHospitalName, ResolvedHospitalNameInstr,
                                                        ResolvedHospitalCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedHospitalName, ResolvedHospitalNameInstr)
        ElseIf ResolvedMallId > 0 Then
            If IsColumbusMallLanding() Then
                ' SEO-аудит 31.12.2026: добавляем синонимы ТРЦ/Колумбус и живую цену
                ' в <title>. H1 строится отдельно ниже (GetPageH1), без ценового хвоста.
                ' 31.12.2026: короткий вариант (65 знаков) — кириллическое имя бренда,
                ' метро и цена попадают в видимую часть сниппета.
                baseTitle = "Отели у ТРЦ Колумбус (Columbus) и м. Пражская" & CityInPrepositional(True)
                If ResolvedMinPriceFound.HasValue Then
                    baseTitle &= " — от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) &
                                 " " & PriceFilterCurrencySymbol()
                End If
            Else
                ' То же, что у музея, плюс категория объекта из справочника.
                baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedMallName, ResolvedMallNameInstr,
                                                            ResolvedMallCategory)
                titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedMallName, ResolvedMallNameInstr)
                _genericPlaceH1Base = baseTitle
            End If
        ElseIf ResolvedHallId > 0 Then
            ' К названию дописывается категория из справочника — решение владельца,
            ' см. BuildPlaceTitleBaseWithCategory.
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedHallName, ResolvedHallNameInstr,
                                                        ResolvedHallCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedHallName, ResolvedHallNameInstr)
        ElseIf ResolvedAgencyId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedAgencyName, ResolvedAgencyNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedAgencyName, ResolvedAgencyNameInstr)
        ElseIf ResolvedEduId > 0 Then
            ' То же, что у музея, плюс категория объекта — та же, что уже стоит
            ' в сниппете этой же страницы (json_ таблицы edu_export): тип заведения
            ' из одного названия часто не виден.
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedEduName, ResolvedEduNameInstr,
                                                        ResolvedEduCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedEduName, ResolvedEduNameInstr)
        ElseIf ResolvedStationId > 0 Then
            ' У автовокзала к заголовку добавляется адрес — см. StationAddressSuffix.
            ' Названия у них сплошь одинаковые ("Автовокзал", "Центральный автовокзал"),
            ' и без адреса заголовки сотен страниц совпадали бы слово в слово.
            baseTitle = StationTitle()
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedStationName, ResolvedStationNameInstr)
        ElseIf ResolvedVoenkomatId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedVoenkomatName, ResolvedVoenkomatNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedVoenkomatName, ResolvedVoenkomatNameInstr)
        ElseIf ResolvedComplexId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedComplexName, ResolvedComplexNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedComplexName, ResolvedComplexNameInstr)
        ElseIf ResolvedBathhouseId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedBathhouseName, ResolvedBathhouseNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedBathhouseName, ResolvedBathhouseNameInstr)
        ElseIf ResolvedCourtId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedCourtName, ResolvedCourtNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedCourtName, ResolvedCourtNameInstr)
        ElseIf ResolvedRestaurantId > 0 Then
            ' То же, что у музея, плюс категория объекта из справочника. В таблице
            ' restaurant вперемешку лежат рестораны, кафе, бары, столовые и пиццерии —
            ' по названию вроде "Аврора" или "Рандеву" из заголовка не понять, что это
            ' за место, и категория тут единственное, что различает страницы.
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedRestaurantName, ResolvedRestaurantNameInstr,
                                                        ResolvedRestaurantCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedRestaurantName, ResolvedRestaurantNameInstr)
        ElseIf ResolvedChurchId > 0 Then
            ' То же, что у музея, плюс категория объекта из справочника.
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedChurchName, ResolvedChurchNameInstr,
                                                        ResolvedChurchCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedChurchName, ResolvedChurchNameInstr)
        ElseIf ResolvedZagsId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedZagsName, ResolvedZagsNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedZagsName, ResolvedZagsNameInstr)
        ElseIf ResolvedExpoId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedExpoName, ResolvedExpoNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedExpoName, ResolvedExpoNameInstr)
        ElseIf ResolvedStadiumId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedStadiumName, ResolvedStadiumNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedStadiumName, ResolvedStadiumNameInstr)
        ElseIf ResolvedTheaterId > 0 Then
            ' Падеж у театра может быть собран нами, см. TheaterNameInstrumental.
            baseTitle = BuildPlaceTitleBase(ResolvedTheaterName, TheaterNameInstrumental())
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedTheaterName, TheaterNameInstrumental())
        ElseIf ResolvedNightClubId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedNightClubName, ResolvedNightClubNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedNightClubName, ResolvedNightClubNameInstr)
        ElseIf ResolvedEmbassyId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedEmbassyName, ResolvedEmbassyNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedEmbassyName, ResolvedEmbassyNameInstr)
        ElseIf ResolvedZooId > 0 Then
            ' То же, что у музея, плюс категория объекта.
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedZooName, ResolvedZooNameInstr,
                                                        ResolvedZooCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedZooName, ResolvedZooNameInstr)
        ElseIf ResolvedFsinId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedFsinName, ResolvedFsinNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedFsinName, ResolvedFsinNameInstr)
        ElseIf ResolvedFactoryId > 0 Then
            ' То же, что у музея, плюс категория объекта из справочника. В таблице factories
            ' вперемешку заводы, фабрики, комбинаты и производственные компании — по
            ' названию вроде "Прогресс" или "Заря" из заголовка не понять, что это.
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedFactoryName, ResolvedFactoryNameInstr,
                                                        ResolvedFactoryCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedFactoryName, ResolvedFactoryNameInstr)
        ElseIf ResolvedMfcId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedMfcName, ResolvedMfcNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedMfcName, ResolvedMfcNameInstr)
        ElseIf ResolvedMosqueId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedMosqueName, ResolvedMosqueNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedMosqueName, ResolvedMosqueNameInstr)
        ElseIf ResolvedParkId > 0 Then
            ' То же, что у музея.
            baseTitle = BuildPlaceTitleBase(ResolvedParkName, ResolvedParkNameInstr)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedParkName, ResolvedParkNameInstr)
        ElseIf ResolvedAquaParkId > 0 Then
            ' Здесь падеж несёт ТИП объекта, а не его название, и причина не в красоте:
            ' колонки name_tvor у таблицы aquapark нет вовсе (см. HasTableColumn в
            ' GetAquaParkCoordinatesWithCity), поэтому общая ветка давала "Гостиницы рядом:
            ' Аквапарк Карибия" — с двоеточием вместо живой фразы и вообще без города.
            ' Тип известен из json_ и склоняется по таблице (CategoryInstrumentalForms), а
            ' название остаётся в кавычках в именительном: "Гостиницы рядом с аквапарком
            ' «Карибия» в Сочи".
            '
            ' Типа нет в таблице падежей — остаёмся на прежней формулировке. Так новое
            ' правило не может испортить заголовок там, где падежа мы не знаем.
            baseTitle = BuildPlaceTitleWithCategory(ResolvedAquaParkName, ResolvedAquaParkCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedAquaParkName, ResolvedAquaParkNameInstr)

            If String.IsNullOrEmpty(baseTitle) Then
                baseTitle = BuildPlaceTitleBase(ResolvedAquaParkName, ResolvedAquaParkNameInstr)
            End If
        ElseIf ResolvedVetkaId > 0 Then
            ' У ветки метро своя формулировка, и она не выдумана: ровно так называла страницу
            ' csstest_2 — "рядом с {vetka_pred} линией метро". Падежная колонка не заполнена —
            ' строим фразу из обычного названия, чтобы заголовок не остался без линии вовсе.
            If Not String.IsNullOrEmpty(ResolvedVetkaNamePred) Then
                baseTitle = "Гостиницы рядом с " & H(ResolvedVetkaNamePred) & " линией метро" & AreaSuffix()
                titleBaseWithoutCategory = "Отели рядом с " & H(ResolvedVetkaNamePred) & " линией метро" &
                                           CityInPrepositional(True) & AreaSuffix()
            Else
                baseTitle = "Гостиницы рядом с линией метро " & H(ResolvedVetkaName) & AreaSuffix()
                titleBaseWithoutCategory = "Отели рядом с линией метро " & H(ResolvedVetkaName) &
                                           CityInPrepositional(True) & AreaSuffix()
            End If
            If ResolvedMinPriceFound.HasValue Then
                titleBaseWithoutCategory &= " — от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) &
                                            " " & PriceFilterCurrencySymbol()
            End If
            _genericPlaceH1Base = baseTitle
        ElseIf ResolvedBeachId > 0 Then
            ' То же, что у музея, плюс категория объекта из справочника.
            baseTitle = BuildPlaceTitleBaseWithCategory(ResolvedBeachName, ResolvedBeachNameInstr,
                                                        ResolvedBeachCategory)
            titleBaseWithoutCategory = BuildPlaceTitleNoCategory(ResolvedBeachName, ResolvedBeachNameInstr)
        ElseIf ResolvedDistrictId > 0 Then
            ' У района своя формулировка: гостиницы не "рядом с районом", а "в районе"
            ' (так же было и на старой странице, см. csstest_2).
            baseTitle = "Гостиницы " & H(DistrictWhereText(ResolvedDistrictName)) & AreaSuffix()
            titleBaseWithoutCategory = "Отели " & H(DistrictWhereText(ResolvedDistrictName)) &
                                       CityInPrepositional(True) & AreaSuffix()
            If ResolvedMinPriceFound.HasValue Then
                titleBaseWithoutCategory &= " — от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) &
                                            " " & PriceFilterCurrencySymbol()
            End If
            _genericPlaceH1Base = baseTitle
        ElseIf IsPlainCityLanding() AndAlso Not ResolvedAnyHotelInCity Then
            ' Ни один найденный отель реально не в этом городе (см. ResolvedAnyHotelInCity/
            ' BindResults) — usp_GetLandingPageTitle пишет "в {городе}" не глядя на это, поэтому
            ' её тут не спрашиваем вообще, сразу берём "рядом с" вариант (BuildPageTitleFallback
            ' уже учитывает этот флаг в своей городской ветке).
            baseTitle = BuildPageTitleFallback()
        ElseIf ResolvedStreetId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedStreetNamePred) Then
            ' 31.12.2026: уличный title — «Отели … — от N ₽», H1 остаётся «Гостиницы …».
            ' Для улицы без собственных гостиниц StreetPageHeading даёт «рядом с …».
            baseTitle = StreetPageHeading("Отели")
            If ResolvedMinPriceFound.HasValue Then
                baseTitle &= " — от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol()
            End If
        Else
            Dim spTitle As String = HotelsDb.GetLandingPageTitle(
                ResolvedStreetNamePred, ResolvedCityNamePred, ResolvedStreetName, ResolvedCityName, PartAreaNameForTitle())

            If Not String.IsNullOrEmpty(spTitle) Then
                ' Процедура собирает "сырую" строку из уже резолвленных в VB названий — HTML-кодируем
                ' весь результат разом (эквивалентно кодированию каждого куска отдельно до склейки,
                ' как делает BuildPageTitleFallback, т.к. конкатенация не создаёт новых спецсимволов).
                baseTitle = H(spTitle)
            Else
                baseTitle = BuildPageTitleFallback()
            End If
        End If

        ' 31.12.2026: все объектные лендинги (27 категорий, кроме уже особых
        ' вокзала/ТЦ/науки) получают цену в title по образцу ТЦ. H1 для них —
        ' база без цены (сохранена выше), поэтому title и H1 не совпадают.
        Dim titleBase As String = If(titleBaseWithoutCategory IsNot Nothing, titleBaseWithoutCategory, baseTitle)

        If (IsGenericPlaceLanding() OrElse ResolvedScienceId > 0 OrElse
            (ResolvedMallId > 0 AndAlso Not IsColumbusMallLanding())) AndAlso ResolvedVokId = 0 Then
            _genericPlaceH1Base = baseTitle
            ' Как у ТЦ/метро/улицы: в title — «Отели», в H1 — «Гостиницы»; это
            ' разводит два сильнейших заголовка без потери смысла.
            If titleBase.StartsWith("Гостиницы", StringComparison.Ordinal) Then
                titleBase = "Отели" & titleBase.Substring("Гостиницы".Length)
            End If
            If ResolvedMinPriceFound.HasValue Then
                titleBase &= " — от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol()
            End If
        End If

        _pageTitleCache = AppendFilterSummary(titleBase)
        Return _pageTitleCache
    End Function

    ''' <summary>
    ''' Обычный городской лендинг — без street/vok/metro (см. GetPageDescription/
    ''' CatalogSummarySuffix, тот же признак).
    ''' </summary>
    Private Function IsPlainCityLanding() As Boolean
        Return ResolvedStreetId = 0 AndAlso ResolvedVokId = 0 AndAlso ResolvedMetroId = 0 AndAlso
               ResolvedScienceId = 0 AndAlso ResolvedMuseumId = 0 AndAlso ResolvedHospitalId = 0 AndAlso
               ResolvedMallId = 0 AndAlso ResolvedHallId = 0 AndAlso ResolvedAgencyId = 0 AndAlso
               ResolvedEduId = 0 AndAlso ResolvedStationId = 0 AndAlso ResolvedVoenkomatId = 0 AndAlso
               ResolvedComplexId = 0 AndAlso ResolvedBathhouseId = 0 AndAlso ResolvedCourtId = 0 AndAlso
               ResolvedRestaurantId = 0 AndAlso ResolvedChurchId = 0 AndAlso ResolvedZagsId = 0 AndAlso
               ResolvedExpoId = 0 AndAlso ResolvedStadiumId = 0 AndAlso ResolvedTheaterId = 0 AndAlso
               ResolvedNightClubId = 0 AndAlso ResolvedEmbassyId = 0 AndAlso
               ResolvedZooId = 0 AndAlso ResolvedAquaParkId = 0 AndAlso
               ResolvedFsinId = 0 AndAlso ResolvedFactoryId = 0 AndAlso ResolvedMfcId = 0 AndAlso ResolvedMosqueId = 0 AndAlso ResolvedParkId = 0 AndAlso
               ResolvedVetkaId = 0 AndAlso ResolvedBeachId = 0 AndAlso ResolvedDistrictId = 0
    End Function

    ''' <summary>
    ''' h1 для вокзального лендинга — из готового поля vok.h1 (обычно другая формулировка,
    ''' чем vok.title/&lt;title&gt;), с дописыванием активных фильтров, как и в title. Для
    ''' обычного городского лендинга (см. IsPlainCityLanding) — свой более простой вариант, без
    ''' каталожной приписки из title (CatalogSummarySuffix) и без учёта usp_GetLandingPageTitle:
    ''' h1 и title не должны буквально совпадать (иначе h1 задваивает title без пользы для
    ''' читателя). Для street/metro-лендингов отдельного h1 нет — как и раньше, совпадает с title.
    ''' </summary>
    ''' <summary>
    ''' H1 лендинга аэропорта: единый вид «Отели рядом с аэропортом …» без скобок-вставок.
    ''' В БД у h1 встречаются «Выбрать отель…», «… у Аэропорта …», «Аэропорт …» и город в
    ''' скобках — нормализуем при выводе, не меняя хранимые тексты и не затрагивая вокзалы.
    ''' </summary>
    Private Function GetVokH1Text() As String
        Dim text As String = If(VokPageH1, "").Trim()
        If ResolvedVokType <> 2 OrElse text.Length = 0 Then Return text

        Dim ci As RegexOptions = RegexOptions.IgnoreCase
        text = Regex.Replace(text, "^Аэропорт\s+(.+)$", "Отели рядом с аэропортом $1", ci)
        text = Regex.Replace(text, "^Выбрать\s+отель\b", "Отели", ci)
        text = Regex.Replace(text, "^(?:Отели|Гостиницы|Жильё|Жилье)\s+у\s+Аэропорта\b", "Отели рядом с аэропортом", ci)
        text = Regex.Replace(text, "^(?:Гостиницы|Жильё|Жилье)\b", "Отели", ci)

        Dim noName As Match = Regex.Match(text, "^(.*?аэропортом)\s*\(([^()]+)\)\s*$", ci)
        If noName.Success AndAlso Regex.IsMatch(noName.Groups(1).Value.TrimEnd(), "аэропортом$", ci) Then
            text = noName.Groups(1).Value.TrimEnd() & " " & noName.Groups(2).Value.Trim()
        End If

        Dim withName As Match = Regex.Match(text, "^(.*?аэропортом\s+.+?)\s*\([^()]+\)\s*$", ci)
        If withName.Success Then
            text = withName.Groups(1).Value.TrimEnd()
        End If

        Return text.Trim()
    End Function

    ''' <summary>
    ''' База H1/тайтла вокзала и аэропорта: «Гостиницы/Отели рядом с {твор.}
    ''' {город}». Для vok_type=1 и vok_type=2; старые БД-тексты с эмодзи больше не
    ''' выводятся, если заполнен vok_pred_back.
    ''' </summary>
    Private Function VokzalPageHeading(leadWord As String) As String
        If ResolvedVokId <= 0 OrElse String.IsNullOrEmpty(ResolvedVokNamePred) Then Return ""
        If ResolvedVokType = 3 Then
            ' vok_type=3 — административные округа: в названии уже есть «в … округе»,
            ' поэтому «рядом с в …» давало сломанный заголовок. Шаблон тот же,
            ' что у остальных: «Отели <где> в городе — от N ₽».
            Return leadWord & " " & H(ResolvedVokNamePred.Trim()) & CityInPrepositional(True)
        End If
        Return leadWord & " рядом с " & H(ResolvedVokNamePred) & CityInPrepositional(True)
    End Function
    Protected Function GetPageH1() As String
        ' ?action=online — свой h1: «Гостиницы в Сочи сегодня 29 декабря — найдены
        ' варианты цены от 665 ₽» (решение владельца 29.12.2026). Остальные лендинги —
        ' как раньше.
        If IsOnlineActionRequest() Then
            Return BuildOnlineActionH1()
        End If

        Dim driveTimeH1 As String = BuildDriveTimeH1()
        If driveTimeH1.Length > 0 Then Return driveTimeH1

        If ResolvedVokId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVokNamePred) Then
            ' 31.12.2026: H1 вокзала и аэропорта — единая формулировка с ценой только в title.
            Return AppendFilterSummary(VokzalPageHeading("Гостиницы"))
        End If
        If ResolvedVokId > 0 AndAlso Not String.IsNullOrEmpty(VokPageH1) Then
            Return AppendFilterSummary(H(GetVokH1Text()))
        End If
        If IsColumbusMallLanding() Then
            ' 31.12.2026: H1 — пользовательская формулировка без цены и латиницы;
            ' все ключи (Columbus, метро, цена) остаются в title для сниппета.
            Return AppendFilterSummary("Гостиницы рядом с ТРЦ «Колумбус» (Columbus)" & CityInPrepositional(True))
        End If
        If ResolvedMetroId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMetroName) Then
            ' 31.12.2026: H1 без цены и в старой формулировке; title теперь «Отели у метро …».
            Return AppendFilterSummary("Гостиницы рядом с метро " & H(MetroPageSubjectPlain()) & CityInPrepositional(True))
        End If
        If ResolvedStreetId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedStreetNamePred) Then
            ' H1 улицы — с «Гостиницы» и без цены; title теперь «Отели … — от N ₽».
            Return AppendFilterSummary(StreetPageHeading("Гостиницы"))
        End If
        If IsGenericPlaceLanding() OrElse ResolvedScienceId > 0 OrElse ResolvedMallId > 0 OrElse
           ResolvedVetkaId > 0 OrElse ResolvedDistrictId > 0 Then
            ' H1 объектных типов — прежняя база С категорией (GetPageTitle заполняет её
            ' в _genericPlaceH1Base), а в <title> категории уже нет. Для науки и обычного ТЦ
            ' отдельного H1 раньше не было — теперь он тоже берётся из сохранённой базы.
            GetPageTitle()
            If Not String.IsNullOrEmpty(_genericPlaceH1Base) Then Return AppendFilterSummary(_genericPlaceH1Base)
        End If
        If IsPlainCityLanding() Then
            Return AppendFilterSummary(BuildPlainCityH1Base())
        End If
        Return GetPageTitle()
    End Function

    ''' <summary>
    ''' h1 лендинга при ?action=online: «{обычный заголовок h1 без цифр} сегодня 29
    ''' декабря — найдены варианты цены от 665 ₽». Дату и цену берём из той же текущей
    ''' живой выдачи (DateTime.Today и ResolvedMinPriceFound), что и цифры страницы.
    '''
    ''' Основа — то же начало, что у обычного h1: у городского «Гостиницы в Сочи»
    ''' (BuildPlainCityH1Base без хвоста фактов), у точечного — его собственный заголовок
    ''' (GetPageTitle), у вокзала — VokPageH1. Фильтры в хвост не добавляем: шаблон
    ''' владельца — дата и цена; в title фильтры по-прежнему есть.
    ''' </summary>
    Private Function BuildOnlineActionH1() As String
        Dim baseText As String

        If ResolvedVokId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVokNamePred) Then
            ' В title вокзала/аэропорта теперь есть цена — для online-H1 основа без неё.
            baseText = VokzalPageHeading("Гостиницы")
        ElseIf ResolvedVokId > 0 AndAlso Not String.IsNullOrEmpty(VokPageH1) Then
            baseText = H(GetVokH1Text())
        ElseIf IsGenericPlaceLanding() Then
            ' У объектного title тоже есть « — от N ₽»: берём H1-базу без неё.
            GetPageTitle()
            baseText = If(Not String.IsNullOrEmpty(_genericPlaceH1Base), _genericPlaceH1Base, GetPageTitle())
        ElseIf IsPlainCityLanding() Then
            baseText = BuildPlainCityH1Base()
            Dim dashAt As Integer = baseText.IndexOf(" — ", StringComparison.Ordinal)
            If dashAt >= 0 Then
                baseText = baseText.Substring(0, dashAt)
            End If
        ElseIf ResolvedMetroId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMetroName) Then
            ' В метро-title теперь есть «— от N ₽»; для online-H1 берём чистую основу,
            ' иначе цена повторилась бы дважды.
            baseText = "Гостиницы рядом с метро " & H(MetroPageSubjectPlain()) & CityInPrepositional(True)
        ElseIf ResolvedStreetId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedStreetNamePred) Then
            ' У street-title тоже есть цена: для online-H1 берём основу без неё.
            baseText = StreetPageHeading("Гостиницы")
        Else
            baseText = GetPageTitle()
        End If

        baseText &= " сегодня " & RaspFormat.DayAndMonth(DateTime.Today)

        Dim onlinePrice As Decimal? = ResolvedMinPriceFound
        If onlinePrice.HasValue Then
            baseText &= " — найдены варианты цены от " &
                        FormatPriceWhole(CDbl(onlinePrice.Value)) & " " & PriceFilterCurrencySymbol()
        ElseIf ResolvedHotelsFoundCount > 0 Then
            baseText &= " — найдены варианты"
        End If

        Return baseText
    End Function

    ''' <summary>
    ''' Вступительное слово h1 обычного городского лендинга.
    '''
    ''' Раньше здесь чередовались "Гостиницы", "Отели" и "Жильё" по остатку city_id от деления
    ''' на три — чтобы h1 не совпадал слово в слово с title. Размен не стоил того: треть
    ''' городов получала слово вслепую, безотносительно того, как эти города ищут. Москва
    ''' (city_id = 1) получала "Отели" при запросе "гостиницы Москвы", а h1 — сильнейший сигнал
    ''' страницы после title.
    '''
    ''' Совпадения слово в слово нет и без ротации: title — "Гостиницы Москвы — лучшие цены",
    ''' h1 — "Гостиницы в Москве — найдено N, цены от X ₽". Разные падежи, разные хвосты.
    ''' </summary>
    Private Const PlainCityH1LeadWord As String = "Гостиницы"

    ''' <summary>
    ''' h1 для обычного городского лендинга: "{Гостиницы|Отели|Жильё} {city_pred}{район} —
    ''' найдено N, цены от X ₽, в радиусе R км". В отличие от title (CatalogSummarySuffix,
    ''' usp_GetLandingPageTitle) — своя формулировка и живые цифры текущей выдачи
    ''' (ResolvedHotelsFoundCount/ResolvedMinPriceFound/ResolvedEffectiveRadiusKm, см. BindResults) —
    ''' на первой загрузке страницы (до применения фильтров) это те же цифры, что покажет сама
    ''' выдача чуть ниже, так что расхождений с содержимым страницы нет.
    ''' </summary>
    Private Function BuildPlainCityH1Base() As String
        ' 31.12.2026: «Гостиницы и отели Москвы — 1 225 вариантов от 332 ₽».
        ' Раньше было «Гостиницы в Москве — найдено 1 225 гостиниц…»: форма «найдено
        ' N гостиниц» ломалась на N=281 (нужно «найдена 281 гостиница»). Новая
        ' формулировка использует существительное «вариант» и не зависит от рода.
        Dim leadWord As String = "Гостиницы и отели"
        Dim baseText As String
        If Not ResolvedAnyHotelInCity AndAlso Not String.IsNullOrEmpty(ResolvedCityName) Then
            baseText = leadWord & " рядом с " & H(ResolvedCityName) & AreaSuffix()
        ElseIf Not String.IsNullOrEmpty(ResolvedCityNameGenitive) Then
            baseText = leadWord & " " & H(ResolvedCityNameGenitive) & AreaSuffix()
        ElseIf Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            baseText = leadWord & " " & H(ResolvedCityNamePred) & AreaSuffix()
        ElseIf Not String.IsNullOrEmpty(ResolvedCityName) Then
            baseText = leadWord & " " & H(ResolvedCityTypePred) & " " & H(ResolvedCityName) & AreaSuffix()
        Else
            Return GetPageTitle()
        End If

        If ResolvedHotelsFoundCount > 0 Then
            baseText &= " — " & HotelsFormat.PluralCount(ResolvedHotelsFoundCount, "вариант", "варианта", "вариантов")
            If ResolvedMinPriceFound.HasValue Then
                baseText &= " от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol()
            End If
        End If
        Return baseText
    End Function

    ''' <summary>
    ''' Факты о выдаче: сколько найдено, от какой цены, в каком радиусе — в том виде, в каком
    ''' их можно вставить в текст. Пустой список, если поиск не отработал (ошибка страницы)
    ''' или не нашёл ничего.
    '''
    ''' Общая для h1 городского лендинга и meta description — намеренно. Это те самые цифры,
    ''' которые видно в выдаче ниже на странице; расходиться им нельзя, иначе описание в
    ''' поиске будет обещать не то, что человек увидит, открыв страницу.
    '''
    ''' Значения берутся из полей, которые заполняет BindResults. Он вызывается в Page_Load,
    ''' а &lt;head&gt; рендерится после — так что к моменту сборки description они уже есть.
    ''' </summary>
    Private Function SearchResultFacts(Optional includeCount As Boolean = True, Optional includeRadius As Boolean = True) As List(Of String)
        Dim details As New List(Of String)

        If includeCount AndAlso ResolvedHotelsFoundCount > 0 Then
            details.Add("найдено " & H(HotelsFormat.PluralHotelsCount(ResolvedHotelsFoundCount)))
        End If
        If ResolvedMinPriceFound.HasValue Then
            ' Знак валюты, а не рубль: на страницах Островка цены приходят в выбранной
            ' валюте, и рублёвый знак рядом с суммой в евро — прямая ложь (см.
            ' PriceFilterCurrencySymbol, он же стоит в подписи фильтра цены).
            details.Add("цены от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) &
                " " & PriceFilterCurrencySymbol())
        End If
        If includeRadius AndAlso ResolvedEffectiveRadiusKm > 0 Then
            Dim radiusText As String = If(ResolvedEffectiveRadiusKm = Math.Floor(ResolvedEffectiveRadiusKm),
                CInt(ResolvedEffectiveRadiusKm).ToString(CultureInfo.InvariantCulture),
                ResolvedEffectiveRadiusKm.ToString("0.#", CultureInfo.InvariantCulture))
            details.Add("в радиусе " & radiusText & " км")
        End If

        Return details
    End Function

    ''' <summary>
    ''' Текст под h1 для геолендингов — три абзаца о доступных вариантах, сравнении
    ''' гостиниц и бронировании. Название места и предлог зависят от типа страницы: улица
    ''' и вокзал берут готовые формы street_pred/vok_pred, метро остаётся именительным,
    ''' автовокзал получает фразу из GeoPlacePhrase, район встаёт после "в районе",
    ''' госучреждение — тоже GeoPlacePhrase ("рядом с ...").
    ''' Город берётся из city_pred и city_rod. Готовые абзацы выводятся как HTML.
    ''' </summary>
    Private _landingSeoParagraphs As List(Of String) = Nothing

    ''' <summary>
    ''' Компактная сводка под H1 по РЕАЛЬНЫМ данным всей отфильтрованной выборки:
    ''' ближайший отель с расстоянием и ценой, самый бюджетный вариант с типом и
    ''' названием, средний рейтинг. Поля приходят из result set 3 usp_LandingHotelSearch
    ''' (bigdata); для живой Яндекса и Островка, где их нет, возвращаем пустую строку —
    ''' тогда остаётся прежний текстовый шаблон.
    ''' </summary>
    ''' <summary>
    ''' Сводка для ТРЦ Columbus в компоновке SEO-аудита 31.12.2026: сколько вариантов,
    ''' ближе всех (расстояние по прямой честно подписано), самый бюджетный с типом и
    ''' названием из данных, средний рейтинг. Все цифры — из глобальных агрегатов
    ''' текущего запроса, не зашиты в текст.
    ''' </summary>
    Private Function BuildColumbusMallSummary() As String
        If LandingYandexActive OrElse ResolvedHotelsFoundCount <= 0 Then Return ""

        Dim details As New List(Of String)

        If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso ResolvedNearestPriceFound.HasValue AndAlso
           ResolvedNearestDistanceKm.HasValue Then
            Dim nearestDistanceText As String = ""
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
                nearestDistanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            End If
            If String.IsNullOrEmpty(nearestDistanceText) Then
                nearestDistanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
            End If
            Dim nearestType As String = If(String.IsNullOrEmpty(ResolvedNearestHotelType), "",
                H(ResolvedNearestHotelType.Trim().ToLowerInvariant()) & " ")
            details.Add("ближе всех — " & nearestType & H(ResolvedNearestHotelName) & " (" &
                H(nearestDistanceText) & " от ТЦ по прямой, от " &
                FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь)")
        End If

        If ResolvedMinPriceFound.HasValue Then
            Dim cheapest As String = ""
            If Not String.IsNullOrEmpty(ResolvedCheapestHotelType) Then
                cheapest = H(ResolvedCheapestHotelType.Trim().ToLowerInvariant())
                If Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                    cheapest &= " «" & H(ResolvedCheapestHotelName) & "»"
                End If
            ElseIf Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                cheapest = "«" & H(ResolvedCheapestHotelName) & "»"
            End If
            If cheapest.Length > 0 Then
                details.Add("самый бюджетный — " & cheapest & " от " &
                    FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol())
            Else
                details.Add("самый бюджетный — от " &
                    FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol())
            End If
        End If

        Dim summary As String = "Рядом с ТРЦ Columbus найдено " &
            HotelsFormat.PluralCount(ResolvedHotelsFoundCount, "вариант размещения", "варианта размещения", "вариантов размещения")
        If details.Count > 0 Then
            summary &= ": " & String.Join(", ", details) & "."
        Else
            summary &= "."
        End If

        If ResolvedAverageRating.HasValue Then
            summary &= " Средний рейтинг объектов подборки — " &
                ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " из 5."
        End If

        Return summary
    End Function

    ''' <summary>
    ''' Человекочитаемое имя ТРЦ для FAQ. Для Columbus — бренд с обеими раскладками;
    ''' у остальных — ТЦ и имя из справочника.
    ''' </summary>
    Private Function MallFaqLabel() As String
        If IsColumbusMallLanding() Then Return "ТРЦ Колумбус (Columbus)"
        Return "ТЦ «" & ResolvedMallName & "»"
    End Function

    Private _landingFaqItems As List(Of KeyValuePair(Of String, String)) = Nothing

    ''' <summary>
    ''' FAQ для mall- и science-лендингов и только из реальных данных текущей выборки.
    ''' Одни и те же пары вопрос-ответ идут в видимый блок и в FAQPage JSON-LD.
    ''' Ответ — одна короткая фраза: без шаблонных вопросов про бронирование.
    ''' </summary>
    Protected Function LandingFaqItems() As List(Of KeyValuePair(Of String, String))
        If _landingFaqItems IsNot Nothing Then Return _landingFaqItems
        _landingFaqItems = New List(Of KeyValuePair(Of String, String))

        If ResolvedScienceId > 0 Then
            If Not LandingYandexActive AndAlso ResolvedHotelsFoundCount > 0 Then AppendScienceFaqItems(_landingFaqItems)
            Return _landingFaqItems
        End If

        If ResolvedMetroId > 0 Then
            If Not LandingYandexActive AndAlso ResolvedHotelsFoundCount > 0 Then AppendMetroFaqItems(_landingFaqItems)
            Return _landingFaqItems
        End If

        If ResolvedStreetId > 0 Then
            If Not LandingYandexActive AndAlso ResolvedHotelsFoundCount > 0 Then AppendStreetFaqItems(_landingFaqItems)
            Return _landingFaqItems
        End If

        If ResolvedVokId > 0 AndAlso ResolvedVokType = 1 Then
            If Not LandingYandexActive AndAlso ResolvedHotelsFoundCount > 0 Then AppendVokzalFaqItems(_landingFaqItems)
            Return _landingFaqItems
        End If

        If IsPlainCityLanding() Then
            If Not LandingYandexActive AndAlso ResolvedHotelsFoundCount > 0 Then AppendCityFaqItems(_landingFaqItems)
            Return _landingFaqItems
        End If

        If IsGenericPlaceLanding() Then
            If Not LandingYandexActive AndAlso ResolvedHotelsFoundCount > 0 Then AppendGenericPlaceFaqItems(_landingFaqItems)
            Return _landingFaqItems
        End If

        If ResolvedMallId <= 0 OrElse LandingYandexActive OrElse ResolvedHotelsFoundCount <= 0 Then Return _landingFaqItems
        Dim label As String = MallFaqLabel()

        If ResolvedMinPriceFound.HasValue Then
            Dim priceAnswer As String = "Минимальная цена в подборке — от " &
                FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            If Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                priceAnswer &= " Самый бюджетный вариант — "
                If Not String.IsNullOrEmpty(ResolvedCheapestHotelType) Then
                    priceAnswer &= ResolvedCheapestHotelType.Trim().ToLowerInvariant() & " "
                End If
                priceAnswer &= "«" & ResolvedCheapestHotelName & "»."
            End If
            _landingFaqItems.Add(New KeyValuePair(Of String, String)(
                "Сколько стоит проживание рядом с " & label & "?", priceAnswer))
        End If

        If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso ResolvedNearestPriceFound.HasValue AndAlso
           ResolvedNearestDistanceKm.HasValue Then
            Dim distanceText As String = ""
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
                distanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            End If
            If String.IsNullOrEmpty(distanceText) Then
                distanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
            End If
            Dim nearestAnswer As String = "Ближе всех — "
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) Then
                nearestAnswer &= ResolvedNearestHotelType.Trim().ToLowerInvariant() & " "
            End If
            nearestAnswer &= ResolvedNearestHotelName & ": " & distanceText & " от ТЦ по прямой, от " &
                FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            _landingFaqItems.Add(New KeyValuePair(Of String, String)(
                "Какой отель ближе всего к " & label & "?", nearestAnswer))
        End If

        AddNearestWalkingFaqItem(_landingFaqItems, "Можно ли дойти пешком от отеля до " & label & "?", "от ТЦ")


        If ResolvedAverageRating.HasValue Then
            _landingFaqItems.Add(New KeyValuePair(Of String, String)(
                "Какой средний рейтинг у отелей рядом с " & label & "?",
                "Средний рейтинг объектов подборки — " &
                ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " из 5."))
        End If

        If ResolvedLat <> 0 OrElse ResolvedLng <> 0 Then
            Dim nearestMetro As HotelsDb.NearbyPlace = HotelsDb.GetNearbyPlaces(
                "metro", ResolvedLat, ResolvedLng, 5.0, 20).
                FirstOrDefault(Function(m) m.CityId = ResolvedCityId)
            If nearestMetro IsNot Nothing AndAlso Not String.IsNullOrEmpty(nearestMetro.PlaceName) Then
                _landingFaqItems.Add(New KeyValuePair(Of String, String)(
                    "Какая станция метро ближе всего к " & label & "?",
                    "Ближайшая станция — «" & nearestMetro.PlaceName & "»."))
            End If
        End If

        Return _landingFaqItems
    End Function

    ''' <summary>
    ''' Практичный FAQ-вопрос вместо пересказа счётчика: можно ли дойти до ориентира
    ''' пешком (для вокзала — с чемоданом). Ответ строится по ближайшему объекту:
    ''' расстояние по прямой и оценка минут тем же темпом 13 мин/км, что в карточках.
    ''' Прямая — не маршрут, поэтому в ответе есть оговорка про выход и переход.
    ''' </summary>
    Private Sub AddNearestWalkingFaqItem(ByVal items As List(Of KeyValuePair(Of String, String)), questionText As String, fromPhrase As String)
        If String.IsNullOrEmpty(ResolvedNearestHotelName) OrElse Not ResolvedNearestDistanceKm.HasValue Then Return
        Dim distanceText As String = ""
        Dim distanceKm As Double = ResolvedNearestDistanceKm.Value
        If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
            distanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            Dim computed As Double? = CenterDistanceKm(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            If computed.HasValue Then distanceKm = computed.Value
        End If
        If String.IsNullOrEmpty(distanceText) Then distanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
        If distanceKm <= 0 OrElse Double.IsNaN(distanceKm) Then Return
        Dim minutes As Integer = Math.Max(1, CInt(Math.Round(distanceKm * 13.0, MidpointRounding.AwayFromZero)))
        Dim hotelWord As String = ""
        If Not String.IsNullOrEmpty(ResolvedNearestHotelType) Then hotelWord = ResolvedNearestHotelType.Trim().ToLowerInvariant() & " "
        Dim answer As String
        If distanceKm <= WalkingZoneKm Then
            answer = "Да. Ближайший вариант — " & hotelWord & ResolvedNearestHotelName & ": " & distanceText & " " & fromPhrase &
                     " по прямой, около " & minutes.ToString(CultureInfo.InvariantCulture) & " мин пешком. Это ориентир: реальный маршрут и удобство с чемоданом зависят от выхода и перехода."
        Else
            answer = "Ближайший вариант — " & hotelWord & ResolvedNearestHotelName & ": " & distanceText & " " & fromPhrase &
                     " по прямой. Это больше 1,5 км — с чемоданом лучше предусмотреть транспорт."
        End If
        items.Add(New KeyValuePair(Of String, String)(questionText, answer))
    End Sub
    ''' <summary>
    ''' FAQ для 27 прочих объектных категорий (музеи, театры, аэропорт…):
    ''' цена проживания, ближайший отель и пешая доступность, средний рейтинг и
    ''' ближайшее метро. Формулировки — как у ТЦ, «рядом с …» берём из PlaceNearPhrase
    ''' (для аэропорта — из vok_pred_back).
    ''' </summary>
    Private Sub AppendGenericPlaceFaqItems(ByVal items As List(Of KeyValuePair(Of String, String)))
        Dim nearText As String = GenericPlaceNearPlain()
        If nearText.Length = 0 Then Return

        If ResolvedMinPriceFound.HasValue Then
            Dim priceAnswer As String = "Минимальная цена в подборке — от " &
                FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            If Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                priceAnswer &= " Самый бюджетный вариант — "
                If Not String.IsNullOrEmpty(ResolvedCheapestHotelType) Then
                    priceAnswer &= ResolvedCheapestHotelType.Trim().ToLowerInvariant() & " "
                End If
                priceAnswer &= "«" & ResolvedCheapestHotelName & "»."
            End If
            items.Add(New KeyValuePair(Of String, String)(
                "Сколько стоит проживание " & nearText & "?", priceAnswer))
        End If

        If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso ResolvedNearestPriceFound.HasValue AndAlso
           ResolvedNearestDistanceKm.HasValue Then
            Dim distanceText As String = ""
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
                distanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            End If
            If String.IsNullOrEmpty(distanceText) Then distanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
            Dim nearestAnswer As String = "Ближе всех — "
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) Then nearestAnswer &= ResolvedNearestHotelType.Trim().ToLowerInvariant() & " "
            nearestAnswer &= ResolvedNearestHotelName & ": " & distanceText & " от этого места по прямой, от " &
                FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            items.Add(New KeyValuePair(Of String, String)(
                "Какой отель расположен ближе всего " & nearText & "?", nearestAnswer))
        End If

        AddNearestWalkingFaqItem(items, "Можно ли остановиться в пешей доступности " & nearText & "?", "от этого места")

        If ResolvedAverageRating.HasValue Then
            items.Add(New KeyValuePair(Of String, String)(
                "Какой средний рейтинг у отелей " & nearText & "?",
                "Средний рейтинг объектов подборки — " &
                ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " из 5."))
        End If

        If ResolvedLat <> 0 OrElse ResolvedLng <> 0 Then
            Dim nearestMetro As HotelsDb.NearbyPlace = HotelsDb.GetNearbyPlaces("metro", ResolvedLat, ResolvedLng, 5.0, 20).
                FirstOrDefault(Function(m) m.CityId = ResolvedCityId)
            If nearestMetro IsNot Nothing AndAlso Not String.IsNullOrEmpty(nearestMetro.PlaceName) Then
                items.Add(New KeyValuePair(Of String, String)(
                    "Какая станция метро ближе всего " & nearText & "?",
                    "Ближайшая станция — «" & nearestMetro.PlaceName & "»."))
            End If
        End If
    End Sub
    Private _scienceFaqItems As List(Of KeyValuePair(Of String, String)) = Nothing

    ''' <summary>
    ''' Вопросы для лендинга научного центра — из тех же полей выборки, что у ТЦ:
    ''' минимальная цена, ближайший отель, количество, средний рейтинг. Станция метро
    ''' берётся из science.metro_near_json (первый существующий id), а не из координат.
    ''' Название стоит в кавычках, чтобы не зависеть от кривого падежа в name_tvor.
    ''' </summary>
    Private Sub AppendScienceFaqItems(ByVal items As List(Of KeyValuePair(Of String, String)))
        Dim scienceName As String = If(ResolvedScienceName Is Nothing, "", ResolvedScienceName.Trim())
        If scienceName.Length = 0 Then Return
        Dim scienceWhere As String = "рядом с научным центром «" & scienceName & "»"
        Dim scienceTo As String = "к научному центру «" & scienceName & "»"

        If ResolvedMinPriceFound.HasValue Then
            Dim priceAnswer As String = "Минимальная цена в подборке — от " &
                FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            If Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                priceAnswer &= " Самый бюджетный вариант — "
                If Not String.IsNullOrEmpty(ResolvedCheapestHotelType) Then
                    priceAnswer &= ResolvedCheapestHotelType.Trim().ToLowerInvariant() & " "
                End If
                priceAnswer &= "«" & ResolvedCheapestHotelName & "»."
            End If
            items.Add(New KeyValuePair(Of String, String)(
                "Сколько стоит проживание " & scienceWhere & "?", priceAnswer))
        End If

        If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso ResolvedNearestPriceFound.HasValue AndAlso
           ResolvedNearestDistanceKm.HasValue Then
            Dim distanceText As String = ""
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
                distanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            End If
            If String.IsNullOrEmpty(distanceText) Then
                distanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
            End If
            Dim nearestAnswer As String = "Ближе всех — "
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) Then
                nearestAnswer &= ResolvedNearestHotelType.Trim().ToLowerInvariant() & " "
            End If
            nearestAnswer &= ResolvedNearestHotelName & ": " & distanceText & " от научного центра по прямой, от " &
                FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            items.Add(New KeyValuePair(Of String, String)(
                "Какой вариант размещения ближе всего " & scienceTo & "?", nearestAnswer))
        End If

        AddNearestWalkingFaqItem(items, "Можно ли дойти пешком от отеля до научного центра «" & scienceName & "»?", "от научного центра")


        If ResolvedAverageRating.HasValue Then
            items.Add(New KeyValuePair(Of String, String)(
                "Какой средний рейтинг у отелей " & scienceWhere & "?",
                "Средний рейтинг объектов подборки — " &
                ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " из 5."))
        End If

        Dim nearestMetroName As String = ""
        If AvailableMetroStations IsNot Nothing Then
            For Each metroId As Integer In ScienceNearIds(ResolvedScienceMetroNearJson, "metro_id")
                Dim station As HotelsDb.MetroStation = AvailableMetroStations.FirstOrDefault(Function(s) s.StationId = metroId)
                If station IsNot Nothing AndAlso Not String.IsNullOrEmpty(station.StationName) Then
                    nearestMetroName = station.StationName
                    Exit For
                End If
            Next
        End If
        If nearestMetroName.Length > 0 Then
            items.Add(New KeyValuePair(Of String, String)(
                "Какая станция метро ближе всего " & scienceTo & "?",
                "Ближайшая станция — «" & nearestMetroName & "»."))
        End If
    End Sub
    Private Const MetroFaqZoneKm As Double = 3.0

    ''' <summary>
    ''' Вопросы для лендинга метро: ближайший вариант, минимальная цена по всей
    ''' текущей выборке (как в title, description и сводке), наличие хостелов по счётчику
    ''' типа из выборки, размер подборки и средний рейтинг. Вопрос про «отель» —
    ''' только если ближайший объект действительно отель/гостиница; иначе нейтральный
    ''' «вариант размещения».
    ''' </summary>
    Private Sub AppendMetroFaqItems(ByVal items As List(Of KeyValuePair(Of String, String)))
        Dim metroName As String = MetroPageSubjectPlain()
        If metroName.Length = 0 Then Return
        Dim metroPhrase As String = "метро " & metroName

        If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso ResolvedNearestPriceFound.HasValue AndAlso
           ResolvedNearestDistanceKm.HasValue Then
            Dim distanceText As String = ""
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
                distanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            End If
            If String.IsNullOrEmpty(distanceText) Then
                distanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
            End If
            Dim placeNoun As String = "вариант размещения"
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) AndAlso
               (ResolvedNearestHotelType.IndexOf("отель", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                ResolvedNearestHotelType.IndexOf("гостиниц", StringComparison.OrdinalIgnoreCase) >= 0) Then
                placeNoun = "отель"
            End If
            Dim nearestAnswer As String = "Ближе всех — "
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) Then
                nearestAnswer &= ResolvedNearestHotelType.Trim().ToLowerInvariant() & " "
            End If
            nearestAnswer &= ResolvedNearestHotelName & ": " & distanceText & " от станции по прямой, от " &
                FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."

            ' 31.12.2026: пересадочный узел — тот же отель обычно так же близок к соседней
            ' станции. Считаем по её собственным координатам, говорим только если <=1.5 км.
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue AndAlso
               GetMetroTransferStations().Count > 0 Then
                Dim closestTransfer As HotelsDb.MetroStation = Nothing
                Dim closestTransferKm As Double = Double.MaxValue
                For Each transfer As HotelsDb.MetroStation In GetMetroTransferStations()
                    If transfer.Latitude = 0 AndAlso transfer.Longitude = 0 Then Continue For
                    Dim transferKm As Double = HotelsDb.HaversineDistanceKm(
                        transfer.Latitude, transfer.Longitude,
                        ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
                    If transferKm < closestTransferKm Then
                        closestTransferKm = transferKm
                        closestTransfer = transfer
                    End If
                Next
                If closestTransfer IsNot Nothing AndAlso closestTransferKm <= WalkingZoneKm Then
                    Dim transferDisplay As String = MetroStationNameWithoutLineSuffix(closestTransfer.StationName)
                    Dim transferLine As String = MetroLineLabel(closestTransfer)
                    nearestAnswer &= " Этот же " & If(placeNoun = "отель", "отель", "вариант размещения") &
                        " — в " & HotelsFormat.FormatDistance(closestTransferKm) & " от м. " & transferDisplay
                    If transferLine.Length > 0 Then nearestAnswer &= " (" & transferLine & ")"
                    nearestAnswer &= "."
                End If
            End If

            items.Add(New KeyValuePair(Of String, String)(
                "Какой " & placeNoun & " ближе всего к " & metroPhrase & "?", nearestAnswer))
        End If

        If ResolvedMinPriceFound.HasValue Then
            items.Add(New KeyValuePair(Of String, String)(
                "Сколько стоит ночь рядом с " & metroPhrase & "?",
                "Минимальная цена в подборке — от " &
                FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."))
        End If

        Dim hostelCount As Integer = 0
        If AvailableTypeCounts IsNot Nothing Then AvailableTypeCounts.TryGetValue("Хостел", hostelCount)
        If hostelCount > 0 Then
            items.Add(New KeyValuePair(Of String, String)(
                "Есть ли хостелы у " & metroPhrase & "?",
                "Да, в подборке " &
                HotelsFormat.PluralCount(hostelCount, "хостел", "хостела", "хостелов") & "."))
        Else
            items.Add(New KeyValuePair(Of String, String)(
                "Есть ли хостелы у " & metroPhrase & "?",
                "Нет, хостелов в текущей подборке нет."))
        End If

        AddNearestWalkingFaqItem(items, "Можно ли дойти пешком от отеля до " & metroPhrase & "?", "от станции")


        If ResolvedAverageRating.HasValue Then
            items.Add(New KeyValuePair(Of String, String)(
                "Какой средний рейтинг у отелей рядом с " & metroPhrase & "?",
                "Средний рейтинг объектов подборки — " &
                ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " из 5."))
        End If
    End Sub
    ''' <summary>
    ''' FAQ уличного лендинга — только из реальных данных текущей выборки: ближайший
    ''' объект, минимум цены с типом/названием cheapest, хостелы по счётчику типа,
    ''' размер подборки и средний рейтинг. Вопросы используют предложный падеж улицы
    ''' (ResolvedStreetNamePred: «на улице Новый Арбат»), поэтому читаются без падежных
    ''' выдумок; текст затем экранирует разметка/JSON-LD.
    ''' </summary>
    Private Sub AppendStreetFaqItems(ByVal items As List(Of KeyValuePair(Of String, String)))
        Dim streetPhrase As String = If(ResolvedStreetNamePred, "").Trim()
        If streetPhrase.Length = 0 Then Return

        If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso ResolvedNearestPriceFound.HasValue AndAlso
           ResolvedNearestDistanceKm.HasValue Then
            Dim distanceText As String = ""
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
                distanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            End If
            If String.IsNullOrEmpty(distanceText) Then
                distanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
            End If
            Dim placeNoun As String = "вариант размещения"
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) AndAlso
               (ResolvedNearestHotelType.IndexOf("отель", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                ResolvedNearestHotelType.IndexOf("гостиниц", StringComparison.OrdinalIgnoreCase) >= 0) Then
                placeNoun = "отель"
            End If
            Dim nearestAnswer As String = "Ближе всех — "
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) Then
                nearestAnswer &= ResolvedNearestHotelType.Trim().ToLowerInvariant() & " "
            End If
            nearestAnswer &= ResolvedNearestHotelName & ": " & distanceText & " от этой улицы по прямой, от " &
                FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            items.Add(New KeyValuePair(Of String, String)(
                "Какой " & placeNoun & " ближе всего " & streetPhrase & "?", nearestAnswer))
        End If

        If ResolvedMinPriceFound.HasValue Then
            Dim priceAnswer As String = "Минимальная цена в подборке — от " &
                FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            If Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                priceAnswer &= " Самый бюджетный вариант — "
                If Not String.IsNullOrEmpty(ResolvedCheapestHotelType) Then
                    priceAnswer &= ResolvedCheapestHotelType.Trim().ToLowerInvariant() & " "
                End If
                priceAnswer &= "«" & ResolvedCheapestHotelName & "»."
            End If
            items.Add(New KeyValuePair(Of String, String)(
                "Сколько стоит самый дешёвый вариант " & streetPhrase & "?", priceAnswer))
        End If

        Dim hostelCount As Integer = 0
        If AvailableTypeCounts IsNot Nothing Then AvailableTypeCounts.TryGetValue("Хостел", hostelCount)
        If hostelCount > 0 Then
            items.Add(New KeyValuePair(Of String, String)(
                "Есть ли хостелы " & streetPhrase & "?",
                "Да, в подборке " & HotelsFormat.PluralCount(hostelCount, "хостел", "хостела", "хостелов") & "."))
        Else
            items.Add(New KeyValuePair(Of String, String)(
                "Есть ли хостелы " & streetPhrase & "?",
                "Нет, хостелов в текущей подборке нет."))
        End If

        AddNearestWalkingFaqItem(items, "Можно ли дойти пешком от отеля до этой улицы?", "от этой улицы")


        If ResolvedAverageRating.HasValue Then
            items.Add(New KeyValuePair(Of String, String)(
                "Какой средний рейтинг у отелей " & streetPhrase & "?",
                "Средний рейтинг объектов подборки — " &
                ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " из 5."))
        End If
    End Sub
    ''' <summary>
    ''' FAQ железнодорожного вокзала из реальных данных выборки: ближайший объект,
    ''' минимальная цена с cheapest, хостелы по счётчику, число вариантов, средний
    ''' рейтинг. Творительный падеж вокзала из БД («Рижским вокзалом») используем после
    ''' «рядом с», чтобы вопрос звучал без выдуманных окончаний.
    ''' </summary>
    Private Sub AppendVokzalFaqItems(ByVal items As List(Of KeyValuePair(Of String, String)))
        Dim vokPhrase As String = If(ResolvedVokNamePred, "").Trim()
        If vokPhrase.Length = 0 Then Return

        If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso ResolvedNearestPriceFound.HasValue AndAlso
           ResolvedNearestDistanceKm.HasValue Then
            Dim distanceText As String = ""
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
                distanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            End If
            If String.IsNullOrEmpty(distanceText) Then
                distanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
            End If
            Dim placeNoun As String = "вариант размещения"
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) AndAlso
               (ResolvedNearestHotelType.IndexOf("отель", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                ResolvedNearestHotelType.IndexOf("гостиниц", StringComparison.OrdinalIgnoreCase) >= 0) Then
                placeNoun = "отель"
            End If
            Dim nearestAnswer As String = "Ближе всех — "
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) Then
                nearestAnswer &= ResolvedNearestHotelType.Trim().ToLowerInvariant() & " "
            End If
            nearestAnswer &= ResolvedNearestHotelName & ": " & distanceText & " от вокзала по прямой, от " &
                FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            items.Add(New KeyValuePair(Of String, String)(
                "Какой " & placeNoun & " расположен ближе всего рядом с " & vokPhrase & "?", nearestAnswer))
        End If

        If ResolvedMinPriceFound.HasValue Then
            Dim priceAnswer As String = "Минимальная цена в подборке — от " &
                FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            If Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                priceAnswer &= " Самый бюджетный вариант — "
                If Not String.IsNullOrEmpty(ResolvedCheapestHotelType) Then
                    priceAnswer &= ResolvedCheapestHotelType.Trim().ToLowerInvariant() & " "
                End If
                priceAnswer &= "«" & ResolvedCheapestHotelName & "»."
            End If
            items.Add(New KeyValuePair(Of String, String)(
                "Сколько стоит ночь рядом с " & vokPhrase & "?", priceAnswer))
        End If

        Dim hostelCount As Integer = 0
        If AvailableTypeCounts IsNot Nothing Then AvailableTypeCounts.TryGetValue("Хостел", hostelCount)
        If hostelCount > 0 Then
            items.Add(New KeyValuePair(Of String, String)(
                "Есть ли хостелы рядом с " & vokPhrase & "?",
                "Да, в подборке " & HotelsFormat.PluralCount(hostelCount, "хостел", "хостела", "хостелов") & "."))
        Else
            items.Add(New KeyValuePair(Of String, String)(
                "Есть ли хостелы рядом с " & vokPhrase & "?",
                "Нет, хостелов в текущей подборке нет."))
        End If

        AddNearestWalkingFaqItem(items, "Можно ли дойти от отеля до вокзала с чемоданом?", "от вокзала")


        If ResolvedAverageRating.HasValue Then
            items.Add(New KeyValuePair(Of String, String)(
                "Какой средний рейтинг у отелей рядом с " & vokPhrase & "?",
                "Средний рейтинг объектов подборки — " &
                ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " из 5."))
        End If
    End Sub
    ''' <summary>
    ''' FAQ городского лендинга — интентовый и из данных всей выборки: где остановиться
    ''' впервые, где дешевле в центре, есть ли хостелы, какой отель ближе к центру.
    ''' Для «в центре» используется min_price_3km (агрегат уже считает SP) — отдельно
    ''' от публичной общей цены title/description. Падежи города берём из city.
    ''' </summary>
    Private Sub AppendCityFaqItems(ByVal items As List(Of KeyValuePair(Of String, String)))
        Dim cityName As String = If(ResolvedCityName, "").Trim()
        If cityName.Length = 0 Then Return
        Dim cityIn As String = CityInPrepositional(False).Trim()
        Dim cityGenitive As String = If(String.IsNullOrEmpty(ResolvedCityNameGenitive), cityName, ResolvedCityNameGenitive).Trim()

        Dim hotelCount As Integer = 0
        Dim hostelCount As Integer = 0
        Dim fiveStarCount As Integer = 0
        If AvailableTypeCounts IsNot Nothing Then
            AvailableTypeCounts.TryGetValue("Отель", hotelCount)
            AvailableTypeCounts.TryGetValue("Хостел", hostelCount)
        End If
        If AvailableStarCounts IsNot Nothing Then AvailableStarCounts.TryGetValue(5, fiveStarCount)

        ' 1. Первый визит — называем центральные районы и реальные размеры типов.
        Dim firstAnswer As String = "Для первого визита удобнее жить в центре — в районах Тверской, Арбат, Хамовники, Пресненский или Замоскворечье: оттуда проще добираться до достопримечательностей."
        If hotelCount > 0 Then
            firstAnswer &= " В подборке " & HotelsFormat.PluralCount(hotelCount, "отель", "отеля", "отелей")
            If hostelCount > 0 Then firstAnswer &= " и " & HotelsFormat.PluralCount(hostelCount, "хостел", "хостела", "хостелов")
        ElseIf hostelCount > 0 Then
            firstAnswer &= " В подборке " & HotelsFormat.PluralCount(hostelCount, "хостел", "хостела", "хостелов")
        Else
            firstAnswer &= " В подборке " & HotelsFormat.PluralCount(ResolvedHotelsFoundCount, "вариант размещения", "варианта размещения", "вариантов размещения")
        End If
        firstAnswer &= "."
        items.Add(New KeyValuePair(Of String, String)("Где остановиться " & cityIn & " в первый раз?", firstAnswer))

        ' 2. Дешёвый ночлег именно в центре — min_price_3km, не общая минимальная цена.
        If ResolvedMinPrice3KmFound.HasValue Then
            items.Add(New KeyValuePair(Of String, String)(
                "Где дешевле всего ночевать в центре " & cityGenitive & "?",
                "Минимальная цена в центральной зоне (до 3 км от центра) — от " &
                FormatPriceWhole(CDbl(ResolvedMinPrice3KmFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."))
        End If

        ' 3. Ближайший к центру — конкретный отель, расстояние и цена.
        If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso ResolvedNearestPriceFound.HasValue AndAlso
           ResolvedNearestDistanceKm.HasValue Then
            Dim distanceText As String = ""
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
                distanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            End If
            If String.IsNullOrEmpty(distanceText) Then distanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
            Dim answer As String = "Ближе всех — "
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) Then
                answer &= ResolvedNearestHotelType.Trim().ToLowerInvariant() & " "
            End If
            answer &= ResolvedNearestHotelName & ": " & distanceText & " от центра по прямой, от " &
                      FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            items.Add(New KeyValuePair(Of String, String)(
                "Какой отель ближе всего к центру " & cityGenitive & "?", answer))
        End If

        ' 4. Цена ночи по всей выборке + верхний ориентир (для сравнения с бюджетным).
        If ResolvedMinPriceFound.HasValue Then
            Dim priceAnswer As String = "Минимальная цена в подборке — от " &
                FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            If Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                priceAnswer &= " Самый бюджетный вариант — "
                If Not String.IsNullOrEmpty(ResolvedCheapestHotelType) Then priceAnswer &= ResolvedCheapestHotelType.Trim().ToLowerInvariant() & " "
                priceAnswer &= "«" & ResolvedCheapestHotelName & "»."
            End If
            If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso ResolvedNearestPriceFound.HasValue AndAlso
               Not String.Equals(ResolvedNearestHotelName, ResolvedCheapestHotelName, StringComparison.OrdinalIgnoreCase) Then
                priceAnswer &= " Для сравнения: ближайший к центру " & ResolvedNearestHotelName & " — от " &
                    FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & " за ночь."
            End If
            items.Add(New KeyValuePair(Of String, String)("Сколько стоит ночь " & cityIn & "?", priceAnswer))
        End If

        ' 5. Пятизвёздочные отели — число из счётчика звёздности всей выборки.
        If fiveStarCount > 0 Then
            items.Add(New KeyValuePair(Of String, String)(
                "Сколько " & cityIn & " пятизвёздочных отелей?",
                "В подборке " & HotelsFormat.PluralCount(fiveStarCount, "пятизвёздочный отель", "пятизвёздочных отеля", "пятизвёздочных отелей") & "."))
        End If
    End Sub
    ''' <summary>FAQPage JSON-LD из тех же вопросов и ответов, что видит человек.</summary>
    Protected Function LandingFaqJsonLd() As String
        Dim questions As New List(Of Object)()
        For Each item As KeyValuePair(Of String, String) In LandingFaqItems()
            questions.Add(New Dictionary(Of String, Object) From {
                {"@type", "Question"},
                {"name", item.Key},
                {"acceptedAnswer", New Dictionary(Of String, Object) From {
                    {"@type", "Answer"}, {"text", item.Value}}}})
        Next
        Dim root As New Dictionary(Of String, Object) From {
            {"@context", "https://schema.org"},
            {"@type", "FAQPage"},
            {"mainEntity", questions}}
        Dim serializer As New JavaScriptSerializer()
        serializer.MaxJsonLength = Integer.MaxValue
        Return serializer.Serialize(root)
    End Function

    Private _mallNearbyCollectionsHtml As String = Nothing

    ''' <summary>
    ''' «Популярные подборки рядом» на mall-лендинге: до 3 ближайших станций метро и до
    ''' 3 других ТЦ того же города. Ссылки строятся только по реальным записям с городом
    ''' (город нужен для URL); текущий ТЦ в список не попадает. Анкоры — с названием
    ''' сущности, а не «подробнее». Всё считается из координат и справочников, поэтому
    ''' на разных страницах набор ссылок разный.
    ''' </summary>
    Private _genericPlaceNearbyCollectionsHtml As String = Nothing

    ''' <summary>
    ''' «Популярные подборки рядом» для 27 прочих объектных лендингов — по образцу ТЦ:
    ''' до 3 ближайших станций метро (до 5 км) и до 3 ближайших торговых центров
    ''' (до 30 км), только своего города. Считаем по координатам объекта, а не по
    ''' ручным спискам. Нет координат/соседей — пустая строка, шаблон не ломается.
    ''' </summary>
    Protected Function GenericPlaceNearbyCollectionsHtml() As String
        If _genericPlaceNearbyCollectionsHtml IsNot Nothing Then Return _genericPlaceNearbyCollectionsHtml
        _genericPlaceNearbyCollectionsHtml = ""
        If Not IsGenericPlaceLanding() OrElse ResolvedLat = 0 OrElse ResolvedLng = 0 Then Return ""

        Dim links As New List(Of String)()
        Dim citySlug As String = HotelsFormat.UrlSlug(ResolvedCityUrl)
        Dim cityIdText As String = ResolvedCityId.ToString(CultureInfo.InvariantCulture)

        For Each station As HotelsDb.NearbyPlace In HotelsDb.GetNearbyPlaces("metro", ResolvedLat, ResolvedLng, 5.0, 20)
            If station.CityId <> ResolvedCityId OrElse links.Count >= 3 Then Continue For
            If String.IsNullOrEmpty(station.PlaceName) OrElse String.IsNullOrEmpty(station.PlaceSlug) Then Continue For
            Dim href As String = "/" & citySlug & "/" & cityIdText & "/metro/" & HttpUtility.UrlPathEncode(station.PlaceSlug) &
                                 "/" & station.PlaceId.ToString(CultureInfo.InvariantCulture)
            links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели у метро " &
                      H(station.PlaceName) & "</span><span class=""nearby-city-meta"">метро</span></a>")
        Next

        Dim mallsShown As Integer = 0
        For Each mall As HotelsDb.NearbyPlace In HotelsDb.GetNearbyPlaces("torg_center", ResolvedLat, ResolvedLng, 30.0, 24)
            If mall.CityId <> ResolvedCityId OrElse mall.PlaceId = ResolvedMallId OrElse links.Count >= 6 Then Continue For
            If String.IsNullOrEmpty(mall.PlaceName) OrElse mallsShown >= 3 Then Continue For
            Dim href As String = "/" & citySlug & "/" & cityIdText & "/malls/hotels-near-mall/" &
                                 mall.PlaceId.ToString(CultureInfo.InvariantCulture)
            links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели рядом с ТЦ «" &
                      H(mall.PlaceName) & "»</span><span class=""nearby-city-meta"">торговый центр</span></a>")
            mallsShown += 1
        Next

        ' Если метро/ТЦ рядом мало (небольшой город, Зеленоград, Крекшино), добираем
        ' до шести ссылок ближайшими районами и улицами того же города.
        If links.Count < 6 Then
            For Each area As HotelsDb.NearbyPlace In HotelsDb.GetNearbyPlaces("area", ResolvedLat, ResolvedLng, 30.0, 40)
                If links.Count >= 6 Then Exit For
                If area.CityId <> ResolvedCityId OrElse String.IsNullOrEmpty(area.PlaceName) OrElse String.IsNullOrEmpty(area.PlaceSlug) Then Continue For
                Dim href As String = "/" & citySlug & "/" & cityIdText & "/area/" &
                                     HttpUtility.UrlPathEncode(area.PlaceSlug) & "/" & area.PlaceId.ToString(CultureInfo.InvariantCulture)
                If links.Any(Function(x) x.Contains(href)) Then Continue For
                links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели " &
                          H(DistrictWhereText(area.PlaceName)) & "</span></a>")
            Next
        End If
        If links.Count < 6 Then
            For Each street As HotelsDb.NearbyPlace In HotelsDb.GetNearbyPlaces("street", ResolvedLat, ResolvedLng, 20.0, 40)
                If links.Count >= 6 Then Exit For
                If street.CityId <> ResolvedCityId OrElse String.IsNullOrEmpty(street.PlaceName) OrElse String.IsNullOrEmpty(street.PlaceSlug) Then Continue For
                Dim href As String = "/" & citySlug & "/" & cityIdText & "/street/" &
                                     HttpUtility.UrlPathEncode(street.PlaceSlug) & "/" & street.PlaceId.ToString(CultureInfo.InvariantCulture)
                If links.Any(Function(x) x.Contains(href)) Then Continue For
                links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели рядом: " &
                          H(street.PlaceName) & "</span></a>")
            Next
        End If

        If links.Count = 0 Then Return _genericPlaceNearbyCollectionsHtml
        _genericPlaceNearbyCollectionsHtml = "<section class=""nearby-cities nearby-collections"" aria-labelledby=""nearbyCollectionsTitle"">" &
            "<h2 class=""nearby-cities-title"" id=""nearbyCollectionsTitle"">Популярные подборки рядом</h2>" &
            "<div class=""nearby-cities-list"">" & String.Join("", links) & "</div></section>"
        Return _genericPlaceNearbyCollectionsHtml
    End Function
    Protected Function NearbyCollectionsHtml() As String
        If IsPlainCityLanding() Then Return CityPopularDirectionsHtml()
        ' Вокзалы и аэропорты: у обоих в строке vok есть готовые metro_near_json/street_near_json/malls_near_json.
        If ResolvedVokId > 0 Then Return VokzalNearbyCollectionsHtml()
        If ResolvedStreetId > 0 Then Return StreetNearbyCollectionsHtml()
        If ResolvedMetroId > 0 Then Return MetroNearbyCollectionsHtml()
        If ResolvedScienceId > 0 Then Return ScienceNearbyCollectionsHtml()
        If IsGenericPlaceLanding() Then Return GenericPlaceNearbyCollectionsHtml()
        If _mallNearbyCollectionsHtml IsNot Nothing Then Return _mallNearbyCollectionsHtml
        _mallNearbyCollectionsHtml = ""

        If ResolvedMallId <= 0 OrElse ResolvedLat = 0 OrElse ResolvedLng = 0 Then Return ""

        Dim links As New List(Of String)()
        Dim citySlug As String = HotelsFormat.UrlSlug(ResolvedCityUrl)

        For Each station As HotelsDb.NearbyPlace In HotelsDb.GetNearbyPlaces("metro", ResolvedLat, ResolvedLng, 5.0, 20)
            If station.CityId <> ResolvedCityId OrElse links.Count >= 3 Then Continue For
            If String.IsNullOrEmpty(station.PlaceName) OrElse String.IsNullOrEmpty(station.PlaceSlug) Then Continue For
            Dim href As String = "/" & citySlug & "/" & ResolvedCityId.ToString(CultureInfo.InvariantCulture) &
                "/metro/" & HttpUtility.UrlPathEncode(station.PlaceSlug) & "/" &
                station.PlaceId.ToString(CultureInfo.InvariantCulture)
            links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели у метро " &
                      H(station.PlaceName) & "</span><span class=""nearby-city-meta"">метро</span></a>")
        Next

        Dim mallsShown As Integer = 0
        For Each mall As HotelsDb.NearbyPlace In HotelsDb.GetNearbyPlaces("torg_center", ResolvedLat, ResolvedLng, 30.0, 24)
            If mall.CityId <> ResolvedCityId OrElse mall.PlaceId = ResolvedMallId OrElse links.Count >= 6 Then Continue For
            If String.IsNullOrEmpty(mall.PlaceName) OrElse mallsShown >= 3 Then Continue For
            Dim href As String = "/" & citySlug & "/" & ResolvedCityId.ToString(CultureInfo.InvariantCulture) &
                "/malls/hotels-near-mall/" & mall.PlaceId.ToString(CultureInfo.InvariantCulture)
            links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели рядом с ТЦ «" &
                      H(mall.PlaceName) & "»</span><span class=""nearby-city-meta"">торговый центр</span></a>")
            mallsShown += 1
        Next

        If links.Count = 0 Then Return _mallNearbyCollectionsHtml

        _mallNearbyCollectionsHtml = "<section class=""nearby-cities nearby-collections"" aria-labelledby=""nearbyCollectionsTitle"">" &
            "<h2 class=""nearby-cities-title"" id=""nearbyCollectionsTitle"">Популярные подборки рядом</h2>" &
            "<div class=""nearby-cities-list"">" & String.Join("", links) & "</div></section>"
        Return _mallNearbyCollectionsHtml
    End Function
    Private _cityPopularDirectionsHtml As String = Nothing

    Private Function CityHubLink(href As String, linkName As String, meta As String, cssClass As String) As String
        Return "<a class=""nearby-city " & cssClass & """ href=""" & H(href) & """><span class=""nearby-city-name"">" &
               H(linkName) & "</span><span class=""nearby-city-meta"">" & H(meta) & "</span></a>"
    End Function

    Private Function CityHubGroup(title As String, links As List(Of String)) As String
        If links Is Nothing OrElse links.Count = 0 Then Return ""
        Return "<div class=""city-hub-group""><h3 class=""city-hub-group-title"">" & H(title) &
               "</h3><div class=""nearby-cities-list"">" & String.Join("", links) & "</div></div>"
    End Function

    ''' <summary>
    ''' «Популярные направления» на московской городской странице — разводящий хаб
    ''' на существующие метро-, районные, вокзальные, аэропортовые и фильтровые
    ''' страницы. Метро и районы берём из уже загруженных AvailableMetroStations/
    ''' AvailableDistricts; станции и аэропорты — из GetVokzalsForCity. Для остальных
    ''' городов блок пока не выводится.
    ''' </summary>
    Protected Function CityPopularDirectionsHtml() As String
        If _cityPopularDirectionsHtml IsNot Nothing Then Return _cityPopularDirectionsHtml
        _cityPopularDirectionsHtml = ""
        If ResolvedCityId <> 1 OrElse Not IsPlainCityLanding() Then Return ""

        Dim citySlug As String = HotelsFormat.UrlSlug(ResolvedCityUrl)
        Dim cityIdText As String = ResolvedCityId.ToString(CultureInfo.InvariantCulture)
        Dim basePath As String = "/" & citySlug & "/" & cityIdText
        Dim groups As New List(Of String)()

        ' Популярные места — прежние закреплённые поводы (Новый Арбат и Columbus).
        Dim places As New List(Of String)()
        places.Add(CityHubLink(basePath & "/street/novyj_arbat_ulitsa/2059", "Отели на Новом Арбате", "улица", "nearby-city-street"))
        places.Add(CityHubLink(basePath & "/malls/hotels-near-mall/107813", "Отели рядом с ТРЦ «Колумбус» (Columbus)", "торговый центр", "nearby-city-mall"))
        groups.Add(CityHubGroup("Популярные места", places))

        ' Станции метро: узнаваемые центральные и транспортные узлы Москвы.
        Dim metroLinks As New List(Of String)()
        If AvailableMetroStations IsNot Nothing Then
            For Each stationId As Integer In New Integer() {183, 238, 5, 81, 170, 26, 60, 46, 141}
                Dim station As HotelsDb.MetroStation = AvailableMetroStations.FirstOrDefault(Function(s) s.StationId = stationId)
                If station Is Nothing OrElse String.IsNullOrEmpty(station.StationName) Then Continue For
                Dim stationName As String = MetroStationNameWithoutLineSuffix(station.StationName)
                metroLinks.Add(CityHubLink(MetroStationHref(station), "Отели у метро " & stationName, "метро", "nearby-city-metro"))
            Next
        End If
        groups.Add(CityHubGroup("Популярные станции метро", metroLinks))

        ' Районы Москвы — существующие районные лендинги (не выдумываем ЦАО-страниц).
        Dim districtLinks As New List(Of String)()
        If AvailableDistricts IsNot Nothing Then
            For Each areaId As Integer In New Integer() {3, 101, 108, 80, 6, 29, 57, 28}
                Dim area As HotelsDb.CityDistrict = AvailableDistricts.FirstOrDefault(Function(a) a.AreaId = areaId)
                If area Is Nothing OrElse String.IsNullOrEmpty(area.AreaSlug) OrElse String.IsNullOrEmpty(area.AreaName) Then Continue For
                Dim areaHref As String = basePath & "/area/" & HotelsFormat.UrlSlug(area.AreaSlug) & "/" & area.AreaId.ToString(CultureInfo.InvariantCulture)
                districtLinks.Add(CityHubLink(areaHref, "Отели " & DistrictWhereText(area.AreaName), "район", "nearby-city-area"))
            Next
        End If
        groups.Add(CityHubGroup("Районы Москвы", districtLinks))

        ' Вокзалы (все действующие записи города) и три основных аэропорта.
        Dim transportLinks As New List(Of String)()
        For Each station As HotelsDb.VokzalListItem In HotelsDb.GetVokzalsForCity(ResolvedCityId, 1)
            Dim stationLabel As String = If(station.VokName, "").Trim()
            If stationLabel.Length = 0 Then Continue For
            If Not stationLabel.EndsWith("вокзал", StringComparison.OrdinalIgnoreCase) Then stationLabel &= " вокзал"
            Dim stationHref As String = basePath & "/vokzal/" & HotelsFormat.UrlSlug(station.VokUrl) & "/" & station.VokId.ToString(CultureInfo.InvariantCulture)
            transportLinks.Add(CityHubLink(stationHref, stationLabel, "отели рядом", "nearby-city-vokzal"))
        Next
        Dim majorAirports As String() = {"Шереметьево", "Внуково", "Домодедово"}
        For Each airport As HotelsDb.VokzalListItem In HotelsDb.GetVokzalsForCity(ResolvedCityId, 2)
            Dim airportLabel As String = If(airport.VokName, "").Trim()
            If airportLabel.Length = 0 Then Continue For
            Dim isMajor As Boolean = False
            For Each airportName As String In majorAirports
                If airportLabel.IndexOf(airportName, StringComparison.OrdinalIgnoreCase) >= 0 Then isMajor = True
            Next
            If Not isMajor Then Continue For
            Dim airportHref As String = basePath & "/aeroport/" & HotelsFormat.UrlSlug(airport.VokUrl) & "/" & airport.VokId.ToString(CultureInfo.InvariantCulture)
            transportLinks.Add(CityHubLink(airportHref, airportLabel, "отели рядом", "nearby-city-aeroport"))
        Next
        groups.Add(CityHubGroup("Вокзалы и аэропорты", transportLinks))

        ' Подборки по звёздности/типу/цене. Количество показываем там, где оно уже есть
        ' в фасетах; для апартаментов отдельный счётчик не врём.
        Dim collectionLinks As New List(Of String)()
        Dim fourFiveCount As Integer = StarHotelCount(4) + StarHotelCount(5)
        If fourFiveCount > 0 Then
            collectionLinks.Add(CityHubLink(basePath & "?stars=4&stars=5", "Отели 4–5★",
                HotelsFormat.PluralCount(fourFiveCount, "вариант", "варианта", "вариантов"), "nearby-city-collection"))
        End If
        Dim cityHostelCount As Integer = TypeHotelCount("Хостел")
        If cityHostelCount > 0 Then
            collectionLinks.Add(CityHubLink(basePath & "?ytype=" & Uri.EscapeDataString("Хостел"), "Хостелы",
                HotelsFormat.PluralCount(cityHostelCount, "вариант", "варианта", "вариантов"), "nearby-city-collection"))
        End If
        collectionLinks.Add(CityHubLink(basePath & "?ytype=" & Uri.EscapeDataString("Апартаменты"), "Апартаменты", "тип размещения", "nearby-city-collection"))
        collectionLinks.Add(CityHubLink(basePath & "?pricemax=3000&ytype=" & Uri.EscapeDataString("Отель"), "Недорогие отели до 3 000 ₽", "подборка по цене", "nearby-city-collection"))
        groups.Add(CityHubGroup("Подборки отелей", collectionLinks))

        _cityPopularDirectionsHtml = "<section class=""nearby-cities nearby-collections city-hub"" aria-labelledby=""popularDirectionsTitle"">" &
            "<h2 class=""nearby-cities-title"" id=""popularDirectionsTitle"">Популярные направления</h2>" & String.Join("", groups) & "</section>"
        Return _cityPopularDirectionsHtml
    End Function
    Private _vokzalNearbyCollectionsHtml As String = Nothing

    ''' <summary>
    ''' «Популярные подборки рядом» на лендинге железнодорожного вокзала или аэропорта.
    ''' Источник — готовые массивы строки vok: metro_near_json (2 действующие станции
    ''' метро, без МЦК/МЦД/монорельса), street_near_json (2 улицы) и malls_near_json
    ''' (2 торговых центра). Записи другого города и несуществующие id пропускаем.
    ''' Каждая ссылка — на реальную карточку с ключевым анкором; всего до 6 ссылок.
    ''' </summary>
    Protected Function VokzalNearbyCollectionsHtml() As String
        If _vokzalNearbyCollectionsHtml IsNot Nothing Then Return _vokzalNearbyCollectionsHtml
        _vokzalNearbyCollectionsHtml = ""
        If ResolvedVokId <= 0 Then Return ""

        Dim links As New List(Of String)()
        Dim usedHrefs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim citySlug As String = HotelsFormat.UrlSlug(ResolvedCityUrl)
        Dim cityIdText As String = ResolvedCityId.ToString(CultureInfo.InvariantCulture)

        Dim metroShown As Integer = 0
        For Each metroId As Integer In ScienceNearIds(ResolvedVokMetroNearJson, "metro_id")
            If metroShown >= 2 Then Exit For
            If AvailableMetroStations Is Nothing Then Exit For
            Dim station As HotelsDb.MetroStation = AvailableMetroStations.FirstOrDefault(Function(s) s.StationId = metroId)
            If station Is Nothing OrElse String.IsNullOrEmpty(station.StationName) OrElse Not IsMetroInterchangeLine(station) Then Continue For
            Dim href As String = MetroStationHref(station)
            If Not usedHrefs.Add(href) Then Continue For
            links.Add("<a class=""nearby-city nearby-city-metro"" href=""" & href & """><span class=""nearby-city-name"">Отели у метро " &
                      H(station.StationName) & "</span><span class=""nearby-city-meta"">метро</span></a>")
            metroShown += 1
        Next

        Dim streetShown As Integer = 0
        For Each streetId As Integer In ScienceNearIds(ResolvedVokStreetNearJson, "street_id")
            If streetShown >= 2 Then Exit For
            Dim street As GeoPoint = HotelsDb.GetStreetCoordinatesWithCity(streetId)
            If street Is Nothing OrElse street.CityId <> ResolvedCityId OrElse String.IsNullOrEmpty(street.StreetUrlSlug) OrElse
               String.IsNullOrEmpty(street.StreetNamePrepositional) Then Continue For
            Dim href As String = "/" & citySlug & "/" & cityIdText & "/street/" &
                HotelsFormat.UrlSlug(street.StreetUrlSlug) & "/" & streetId.ToString(CultureInfo.InvariantCulture)
            If Not usedHrefs.Add(href) Then Continue For
            links.Add("<a class=""nearby-city nearby-city-street"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели " &
                      H(street.StreetNamePrepositional) & "</span></a>")
            streetShown += 1
        Next

        Dim mallShown As Integer = 0
        For Each mallId As Integer In ScienceNearIds(ResolvedVokMallsNearJson, "id")
            If mallShown >= 2 Then Exit For
            Dim mall As GeoPoint = HotelsDb.GetMallCoordinatesWithCity(mallId)
            If mall Is Nothing OrElse mall.CityId <> ResolvedCityId OrElse String.IsNullOrEmpty(mall.MallName) Then Continue For
            Dim href As String = "/" & citySlug & "/" & cityIdText & "/malls/hotels-near-mall/" & mallId.ToString(CultureInfo.InvariantCulture)
            If Not usedHrefs.Add(href) Then Continue For
            links.Add("<a class=""nearby-city nearby-city-mall"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели рядом с ТЦ «" &
                      H(mall.MallName) & "»</span><span class=""nearby-city-meta"">торговый центр</span></a>")
            mallShown += 1
        Next

        If links.Count = 0 Then Return _vokzalNearbyCollectionsHtml
        _vokzalNearbyCollectionsHtml = "<section class=""nearby-cities nearby-collections"" aria-labelledby=""nearbyCollectionsTitle"">" &
            "<h2 class=""nearby-cities-title"" id=""nearbyCollectionsTitle"">Популярные подборки рядом</h2>" &
            "<div class=""nearby-cities-list"">" & String.Join("", links) & "</div></section>"
        Return _vokzalNearbyCollectionsHtml
    End Function
    Private Const NewArbatStreetId As Integer = 2059
    Private _streetNearbyCollectionsHtml As String = Nothing

    ''' <summary>
    ''' «Популярные подборки рядом» на улично-лендинге: до 4 улиц и до 3 районов.
    ''' Для Нового Арбата (id 2059, Москва) состав закреплён редакционно по SEO-аудиту:
    ''' Старый Арбат (улица Арбат, 113), Большая Никитская (266), Поварская (2274),
    ''' переулок Сивцев Вражек (2658) и районы Арбат, Хамовники, Пресненский.
    ''' Для остальных улиц — ближайшие улицы того же города по координатам
    ''' (GetNearbyPlaces("street"), только записи с заполненным street_pred) и три
    ''' ближайших района (GetNearbyPlaces("area")).
    ''' </summary>
    Protected Function StreetNearbyCollectionsHtml() As String
        If _streetNearbyCollectionsHtml IsNot Nothing Then Return _streetNearbyCollectionsHtml
        _streetNearbyCollectionsHtml = ""
        If ResolvedStreetId <= 0 OrElse String.IsNullOrEmpty(ResolvedStreetNamePred) Then Return ""

        Dim links As New List(Of String)()
        Dim usedHrefs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim citySlug As String = HotelsFormat.UrlSlug(ResolvedCityUrl)
        Dim cityIdText As String = ResolvedCityId.ToString(CultureInfo.InvariantCulture)
        Dim isNewArbat As Boolean = (ResolvedCityId = 1 AndAlso ResolvedStreetId = NewArbatStreetId)

        If isNewArbat Then
            For Each neighbourId As Integer In New Integer() {113, 266, 2274, 2658}
                Dim neighbour As GeoPoint = HotelsDb.GetStreetCoordinatesWithCity(neighbourId)
                If neighbour Is Nothing OrElse neighbour.CityId <> ResolvedCityId OrElse
                   String.IsNullOrEmpty(neighbour.StreetUrlSlug) OrElse String.IsNullOrEmpty(neighbour.StreetNamePrepositional) Then Continue For
                Dim href As String = "/" & citySlug & "/" & cityIdText & "/street/" &
                    HotelsFormat.UrlSlug(neighbour.StreetUrlSlug) & "/" & neighbourId.ToString(CultureInfo.InvariantCulture)
                If Not usedHrefs.Add(href) Then Continue For
                Dim anchor As String = "Отели " & H(neighbour.StreetNamePrepositional)
                If neighbourId = 113 Then anchor = "Отели на Старом Арбате (улица Арбат)"
                links.Add("<a class=""nearby-city nearby-city-street"" href=""" & H(href) & """><span class=""nearby-city-name"">" &
                          anchor & "</span></a>")
            Next
        Else
            Dim streetsShown As Integer = 0
            For Each candidate As HotelsDb.NearbyPlace In HotelsDb.GetNearbyPlaces("street", ResolvedLat, ResolvedLng, 1.5, 40)
                If streetsShown >= 4 Then Exit For
                If candidate.CityId <> ResolvedCityId OrElse candidate.PlaceId = ResolvedStreetId Then Continue For
                Dim neighbour As GeoPoint = HotelsDb.GetStreetCoordinatesWithCity(candidate.PlaceId)
                If neighbour Is Nothing OrElse neighbour.CityId <> ResolvedCityId OrElse
                   String.IsNullOrEmpty(neighbour.StreetUrlSlug) OrElse String.IsNullOrEmpty(neighbour.StreetNamePrepositional) Then Continue For
                Dim href As String = "/" & citySlug & "/" & cityIdText & "/street/" &
                    HotelsFormat.UrlSlug(neighbour.StreetUrlSlug) & "/" & candidate.PlaceId.ToString(CultureInfo.InvariantCulture)
                If Not usedHrefs.Add(href) Then Continue For
                links.Add("<a class=""nearby-city nearby-city-street"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели " &
                          H(neighbour.StreetNamePrepositional) & "</span></a>")
                streetsShown += 1
            Next
        End If

        Dim areaCandidates As List(Of HotelsDb.NearbyPlace) = HotelsDb.GetNearbyPlaces("area", ResolvedLat, ResolvedLng, 15.0, 1000)
        If isNewArbat Then
            For Each areaId As Integer In New Integer() {3, 108, 80}
                Dim area As HotelsDb.NearbyPlace = areaCandidates.FirstOrDefault(Function(a) a.PlaceId = areaId AndAlso a.CityId = ResolvedCityId)
                If area Is Nothing OrElse String.IsNullOrEmpty(area.PlaceName) OrElse String.IsNullOrEmpty(area.PlaceSlug) Then Continue For
                Dim href As String = "/" & citySlug & "/" & cityIdText & "/area/" &
                    HttpUtility.UrlPathEncode(area.PlaceSlug) & "/" & area.PlaceId.ToString(CultureInfo.InvariantCulture)
                If Not usedHrefs.Add(href) Then Continue For
                links.Add("<a class=""nearby-city nearby-city-area"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели " &
                          H(DistrictWhereText(area.PlaceName)) & "</span></a>")
            Next
        Else
            Dim areasShown As Integer = 0
            For Each area As HotelsDb.NearbyPlace In areaCandidates
                If areasShown >= 3 Then Exit For
                If area.CityId <> ResolvedCityId OrElse String.IsNullOrEmpty(area.PlaceName) OrElse String.IsNullOrEmpty(area.PlaceSlug) Then Continue For
                Dim href As String = "/" & citySlug & "/" & cityIdText & "/area/" &
                    HttpUtility.UrlPathEncode(area.PlaceSlug) & "/" & area.PlaceId.ToString(CultureInfo.InvariantCulture)
                If Not usedHrefs.Add(href) Then Continue For
                links.Add("<a class=""nearby-city nearby-city-area"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели " &
                          H(DistrictWhereText(area.PlaceName)) & "</span></a>")
                areasShown += 1
            Next
        End If

        If links.Count = 0 Then Return _streetNearbyCollectionsHtml
        _streetNearbyCollectionsHtml = "<section class=""nearby-cities nearby-collections"" aria-labelledby=""nearbyCollectionsTitle"">" &
            "<h2 class=""nearby-cities-title"" id=""nearbyCollectionsTitle"">Популярные подборки рядом</h2>" &
            "<div class=""nearby-cities-list"">" & String.Join("", links) & "</div></section>"
        Return _streetNearbyCollectionsHtml
    End Function
    Private _metroNearbyCollectionsHtml As String = Nothing

    ''' <summary>
    ''' «Популярные подборки рядом» на лендинге метро: до 4 соседних станций той же
    ''' линии (по metro.vetka_index, от ближайших по номеру), затем до 3 районов по
    ''' координатам (GetNearbyPlaces("area")). Текущая станция не дублируется. Анкоры —
    ''' «Отели у метро …» и «Отели в районе …», у каждой ссылки тип в подписи.
    ''' </summary>
    ''' <summary>
    ''' Порядок соседних станций для блока ссылок: одна предыдущая по линии, затем
    ''' следующие три по возрастанию номера. У конечной станции, где «следующих» нет,
    ''' добор идёт в обратную сторону. Возвращает меньший приоритет для более близких.
    ''' </summary>
    Private Function MetroNeighbourPriority(candidateIndex As Integer, currentIndex As Integer) As Integer
        If candidateIndex = currentIndex - 1 Then Return 0
        If candidateIndex > currentIndex Then Return candidateIndex - currentIndex
        Return 1000 + (currentIndex - candidateIndex)
    End Function
    Protected Function MetroNearbyCollectionsHtml() As String
        If _metroNearbyCollectionsHtml IsNot Nothing Then Return _metroNearbyCollectionsHtml
        _metroNearbyCollectionsHtml = ""
        If ResolvedMetroId <= 0 OrElse AvailableMetroStations Is Nothing Then Return ""

        Dim links As New List(Of String)()
        Dim usedHrefs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim citySlug As String = HotelsFormat.UrlSlug(ResolvedCityUrl)
        Dim cityIdText As String = ResolvedCityId.ToString(CultureInfo.InvariantCulture)
        Dim currentStation As HotelsDb.MetroStation = AvailableMetroStations.
            FirstOrDefault(Function(s) s.StationId = ResolvedMetroId)

        ' 31.12.2026: пересадочные станции — строго первыми в блоке, с пометкой линии.
        ' На узел тратим до четырёх станционных ссылок (пересадки + соседи по своей
        ' ветке), чтобы вместе с тремя районами остаться в лимите 7 ссылок.
        Dim transferShown As Integer = 0
        For Each transfer As HotelsDb.MetroStation In GetMetroTransferStations()
            If transferShown >= 4 Then Exit For
            Dim transferHref As String = MetroStationHref(transfer)
            If Not usedHrefs.Add(transferHref) Then Continue For
            Dim transferName As String = MetroStationNameWithoutLineSuffix(transfer.StationName)
            Dim transferLine As String = MetroLineLabel(transfer)
            Dim transferAnchor As String = "Отели у метро " & H(transferName)
            If transferLine.Length > 0 Then transferAnchor &= " (" & H(transferLine) & ")"
            Dim transferMeta As String = "пересадка"
            If transferLine.Length > 0 Then transferMeta &= " · " & H(transferLine)
            links.Add("<a class=""nearby-city nearby-city-transfer"" href=""" & transferHref & """>" &
                      "<span class=""nearby-city-name"">" & transferAnchor & "</span><span class=""nearby-city-meta"">" &
                      transferMeta & "</span></a>")
            transferShown += 1
        Next

        If currentStation IsNot Nothing AndAlso currentStation.LineId > 0 Then
            Dim sameLine As List(Of HotelsDb.MetroStation) = AvailableMetroStations.
                Where(Function(s) s.LineId = currentStation.LineId AndAlso s.StationId <> currentStation.StationId).
                ToList()
            Dim ordered As List(Of HotelsDb.MetroStation)
            If currentStation.LineIndex > 0 AndAlso sameLine.Any(Function(s) s.LineIndex > 0) Then
                ' Сначала соседи по порядку (следующая станция выигрывает равный шаг),
                ' затем следующие за ними в обе стороны. Так получаются именно соседние
                ' по линии станции, а не случайные ближайшие по прямой.
                ordered = sameLine.
                    Where(Function(s) s.LineIndex > 0).
                    OrderBy(Function(s) MetroNeighbourPriority(s.LineIndex, currentStation.LineIndex)).
                    ThenBy(Function(s) s.LineIndex).ToList()
            Else
                ordered = sameLine.
                    Where(Function(s) s.Latitude <> 0 OrElse s.Longitude <> 0).
                    OrderBy(Function(s) HotelsDb.HaversineDistanceKm(currentStation.Latitude, currentStation.Longitude, s.Latitude, s.Longitude)).
                    ThenBy(Function(s) s.StationId).ToList()
            End If
            Dim sameLineBudget As Integer = Math.Max(0, 4 - transferShown)
            Dim shown As Integer = 0
            For Each station As HotelsDb.MetroStation In ordered
                If shown >= sameLineBudget Then Exit For
                If String.IsNullOrEmpty(station.StationName) Then Continue For
                Dim href As String = MetroStationHref(station)
                If Not usedHrefs.Add(href) Then Continue For
                Dim stationMeta As String = "метро"
                If currentStation.LineIndex > 0 AndAlso station.LineIndex = currentStation.LineIndex - 1 Then
                    stationMeta = "предыдущая по линии"
                ElseIf currentStation.LineIndex > 0 AndAlso station.LineIndex = currentStation.LineIndex + 1 Then
                    stationMeta = "следующая по линии"
                End If
                links.Add("<a class=""nearby-city"" href=""" & href & """><span class=""nearby-city-name"">Отели у метро " &
                          H(station.StationName) & "</span><span class=""nearby-city-meta"">" & stationMeta & "</span></a>")
                shown += 1
            Next
        End If

        Dim areaLat As Double = ResolvedLat
        Dim areaLng As Double = ResolvedLng
        If currentStation IsNot Nothing AndAlso (currentStation.Latitude <> 0 OrElse currentStation.Longitude <> 0) Then
            areaLat = currentStation.Latitude
            areaLng = currentStation.Longitude
        End If
        If areaLat <> 0 OrElse areaLng <> 0 Then
            Dim areasShown As Integer = 0
            For Each area As HotelsDb.NearbyPlace In HotelsDb.GetNearbyPlaces("area", areaLat, areaLng, 10.0, 20)
                If area.CityId <> ResolvedCityId OrElse areasShown >= 3 Then Continue For
                If String.IsNullOrEmpty(area.PlaceName) OrElse String.IsNullOrEmpty(area.PlaceSlug) Then Continue For
                Dim href As String = "/" & citySlug & "/" & cityIdText & "/area/" &
                    HttpUtility.UrlPathEncode(area.PlaceSlug) & "/" & area.PlaceId.ToString(CultureInfo.InvariantCulture)
                If Not usedHrefs.Add(href) Then Continue For
                links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели " &
                          H(DistrictWhereText(area.PlaceName)) & "</span></a>")
                areasShown += 1
            Next
        End If

        If links.Count = 0 Then Return _metroNearbyCollectionsHtml
        _metroNearbyCollectionsHtml = "<section class=""nearby-cities nearby-collections"" aria-labelledby=""nearbyCollectionsTitle"">" &
            "<h2 class=""nearby-cities-title"" id=""nearbyCollectionsTitle"">Популярные подборки рядом</h2>" &
            "<div class=""nearby-cities-list"">" & String.Join("", links) & "</div></section>"
        Return _metroNearbyCollectionsHtml
    End Function
    Private _scienceNearbyCollectionsHtml As String = Nothing

    ''' <summary>
    ''' ID из json-массива science (metro_near_json / vok_near_json / street_near_json)
    ''' в исходном порядке. Записи без dist пропускаем: у vok_near_json служебный id 30
    ''' идёт без расстояния. Битый json не должен ронять страницу — просто пустой список.
    ''' </summary>
    Private Function ScienceNearIds(json As String, idKey As String) As List(Of Integer)
        Dim ids As New List(Of Integer)()
        If String.IsNullOrWhiteSpace(json) Then Return ids
        Try
            Dim serializer As New JavaScriptSerializer()
            serializer.MaxJsonLength = Integer.MaxValue
            Dim rows = serializer.Deserialize(Of List(Of Dictionary(Of String, Object)))(json)
            If rows Is Nothing Then Return ids
            For Each row As Dictionary(Of String, Object) In rows
                If row Is Nothing OrElse Not row.ContainsKey("dist") Then Continue For
                Dim rawId As Object = Nothing
                If Not row.TryGetValue(idKey, rawId) OrElse rawId Is Nothing Then Continue For
                Dim idValue As Integer
                If Integer.TryParse(Convert.ToString(rawId, CultureInfo.InvariantCulture), NumberStyles.Integer,
                                    CultureInfo.InvariantCulture, idValue) AndAlso idValue > 0 Then
                    ids.Add(idValue)
                End If
            Next
        Catch
            ' Пустой список: блок не покажется, но остальная страница останется рабочей.
        End Try
        Return ids
    End Function

    ''' <summary>
    ''' «Популярные подборки рядом» на лендинге научного центра. Соседи берутся из
    ''' science.metro_near_json, science.vok_near_json и science.street_near_json (это
    ''' готовые id из базы, не пересчёт по координатам): по 2 ссылки каждого типа —
    ''' станция метро, вокзал/аэропорт и улица. Если запись не находится в справочнике
    ''' или ведёт в другой город, ссылка не добавляется. Анкоры с названиями мест.
    ''' </summary>
    Private Function ScienceNearbyCollectionsHtml() As String
        If _scienceNearbyCollectionsHtml IsNot Nothing Then Return _scienceNearbyCollectionsHtml
        _scienceNearbyCollectionsHtml = ""
        If ResolvedScienceId <= 0 Then Return ""

        Dim links As New List(Of String)()
        Dim usedHrefs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim citySlug As String = HotelsFormat.UrlSlug(ResolvedCityUrl)
        Dim cityIdText As String = ResolvedCityId.ToString(CultureInfo.InvariantCulture)

        Dim metroShown As Integer = 0
        For Each metroId As Integer In ScienceNearIds(ResolvedScienceMetroNearJson, "metro_id")
            If metroShown >= 2 Then Exit For
            If AvailableMetroStations Is Nothing Then Exit For
            Dim station As HotelsDb.MetroStation = AvailableMetroStations.
                FirstOrDefault(Function(s) s.StationId = metroId)
            If station Is Nothing OrElse String.IsNullOrEmpty(station.StationName) Then Continue For
            Dim stationSlug As String = If(Not String.IsNullOrEmpty(station.Slug), station.Slug, HotelsFormat.Slugify(station.StationName))
            If String.IsNullOrEmpty(stationSlug) Then Continue For
            Dim href As String = "/" & citySlug & "/" & cityIdText & "/metro/" &
                HttpUtility.UrlPathEncode(stationSlug) & "/" & metroId.ToString(CultureInfo.InvariantCulture)
            If Not usedHrefs.Add(href) Then Continue For
            links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели у метро " &
                      H(station.StationName) & "</span><span class=""nearby-city-meta"">метро</span></a>")
            metroShown += 1
        Next

        Dim vokShown As Integer = 0
        For Each vokId As Integer In ScienceNearIds(ResolvedScienceVokNearJson, "vok_id")
            If vokShown >= 2 Then Exit For
            Dim vok As GeoPoint = HotelsDb.GetVokzalCoordinatesWithCity(vokId)
            If vok Is Nothing OrElse vok.CityId <> ResolvedCityId OrElse String.IsNullOrEmpty(vok.VokName) Then Continue For
            Dim vokSegment As String = If(vok.VokType = 2, "aeroport", If(vok.VokType = 1, "vokzal", ""))
            If vokSegment.Length = 0 OrElse String.IsNullOrEmpty(vok.VokUrlSlug) Then Continue For
            Dim href As String = "/" & citySlug & "/" & cityIdText & "/" & vokSegment & "/" &
                HttpUtility.UrlPathEncode(vok.VokUrlSlug) & "/" & vokId.ToString(CultureInfo.InvariantCulture)
            If Not usedHrefs.Add(href) Then Continue For
            Dim anchorTail As String = If(String.IsNullOrEmpty(vok.VokNamePrepositional), vok.VokName, vok.VokNamePrepositional)
            links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">Отели рядом с " &
                      H(anchorTail) & "</span><span class=""nearby-city-meta"">" &
                      If(vok.VokType = 2, "аэропорт", "вокзал") & "</span></a>")
            vokShown += 1
        Next

        Dim streetShown As Integer = 0
        For Each streetId As Integer In ScienceNearIds(ResolvedScienceStreetNearJson, "street_id")
            If streetShown >= 2 Then Exit For
            Dim street As GeoPoint = HotelsDb.GetStreetCoordinatesWithCity(streetId)
            If street Is Nothing OrElse street.CityId <> ResolvedCityId OrElse String.IsNullOrEmpty(street.StreetUrlSlug) Then Continue For
            Dim href As String = "/" & citySlug & "/" & cityIdText & "/street/" &
                HotelsFormat.UrlSlug(street.StreetUrlSlug) & "/" & streetId.ToString(CultureInfo.InvariantCulture)
            If Not usedHrefs.Add(href) Then Continue For
            Dim streetAnchor As String
            If Not String.IsNullOrEmpty(street.StreetNamePrepositional) Then
                streetAnchor = "Отели " & H(street.StreetNamePrepositional)
            ElseIf Not String.IsNullOrEmpty(street.StreetName) Then
                streetAnchor = "Отели на улице " & H(street.StreetName)
            Else
                Continue For
            End If
            links.Add("<a class=""nearby-city"" href=""" & H(href) & """><span class=""nearby-city-name"">" &
                      streetAnchor & "</span></a>")
            streetShown += 1
        Next

        If links.Count = 0 Then Return _scienceNearbyCollectionsHtml
        _scienceNearbyCollectionsHtml = "<section class=""nearby-cities nearby-collections"" aria-labelledby=""nearbyCollectionsTitle"">" &
            "<h2 class=""nearby-cities-title"" id=""nearbyCollectionsTitle"">Популярные подборки рядом</h2>" &
            "<div class=""nearby-cities-list"">" & String.Join("", links) & "</div></section>"
        Return _scienceNearbyCollectionsHtml
    End Function
    ''' <summary>
    ''' Для улицы/переулка без собственных отелей: объясняем, почему в выдаче соседние
    ''' кварталы и отели в километрах от адреса. Ближайшие станции метро берём из того же
    ''' справочника, что и фильтр «Метро» (GetNearbyPlaces, 5 км, первые три).
    ''' </summary>
    Private Function BuildNoStreetHotelsIntroHtml() As String
        If ResolvedStreetId <= 0 OrElse String.IsNullOrEmpty(ResolvedStreetNamePred) Then Return ""
        If StreetMatchedHotels Is Nothing OrElse StreetMatchedHotels.Count > 0 Then Return ""
        EnsureDriveTimeInfo()

        Dim atPlace As String = ResolvedStreetNamePred.Trim()
        If atPlace.Length > 0 Then atPlace = Char.ToUpperInvariant(atPlace(0)) & atPlace.Substring(1)
        ' Для окраинных улиц (Ново-Ковалёво и подобные) «соседние кварталы» обманчивы:
        ' до ближайшего отеля может быть больше 5 км. Тогда говорим фактический радиус
        ' выдачи. Порог в 3 км по прямой плюс активная ветка минут на авто покрывают
        ' и далёкие промзоны, и случаи, где короткая прямая обманчива из-за объезда.
        Dim isFar As Boolean = (ResolvedNearestDistanceKm.HasValue AndAlso ResolvedNearestDistanceKm.Value >= 3.0) OrElse
                               _driveTimeInfo IsNot Nothing
        Dim areaPhrase As String = "в соседних кварталах"
        If isFar AndAlso ResolvedEffectiveRadiusKm > 0 Then
            areaPhrase = "в радиусе " & GeoRadiusText() & " км"
        End If
        Dim text As String = H(atPlace) & " отелей нет — поэтому показаны варианты " & areaPhrase

        If ResolvedLat <> 0 OrElse ResolvedLng <> 0 Then
            Dim stations As List(Of HotelsDb.NearbyPlace) = HotelsDb.GetNearbyPlaces("metro", ResolvedLat, ResolvedLng, 5.0, 20).
                Where(Function(m) m.CityId = ResolvedCityId AndAlso Not String.IsNullOrEmpty(m.PlaceName)).
                Take(3).ToList()
            If stations.Count > 0 Then
                Dim labels As New List(Of String)()
                For Each station As HotelsDb.NearbyPlace In stations
                    Dim stationName As String = MetroStationNameWithoutLineSuffix(station.PlaceName.Trim())
                    Dim parts As String() = stationName.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
                    If parts.Length >= 2 Then
                        Dim first As String = parts(0).ToLowerInvariant()
                        If first = "проспект" OrElse first = "улица" OrElse first = "площадь" OrElse
                           first = "бульвар" OrElse first = "шоссе" OrElse first = "переулок" OrElse
                           first = "набережная" OrElse first = "линия" OrElse first = "аллея" OrElse
                           first = "проезд" OrElse first = "тупик" OrElse first = "тракт" OrElse first = "просека" Then
                            If Char.IsLower(parts(1)(0)) Then
                                parts(1) = Char.ToUpperInvariant(parts(1)(0)) & parts(1).Substring(1)
                            End If
                            stationName = String.Join(" ", parts)
                        End If
                    End If
                    labels.Add("«" & H(stationName) & "»")
                Next
                text &= " и у ближайших станций метро: " & JoinWithAnd(labels)
            End If
        End If
        Return text & "."
    End Function

    Private Function BuildLiveSeoSummary() As String
        If IsColumbusMallLanding() Then Return BuildColumbusMallSummary()
        If LandingYandexActive OrElse ResolvedHotelsFoundCount <= 0 Then Return ""

        Dim parts As New List(Of String)

        Dim streetIntro As String = BuildNoStreetHotelsIntroHtml()
        If streetIntro.Length > 0 Then parts.Add(streetIntro)

        If Not String.IsNullOrEmpty(ResolvedNearestHotelName) AndAlso
           ResolvedNearestDistanceKm.HasValue AndAlso ResolvedNearestPriceFound.HasValue Then
            ' 02.01.2027: в коротком сниппете рядом с названием ближайшего объекта
            ' обязательно пишем его категорию из данных карточки — «апартаменты
            ' Херсонская улица, 21А», «отель …», «хостел …». Раньше тип был только
            ' в FAQ и карточке, а сниппет начинался сразу с имени. Зачин всегда
            ' «Ближайший вариант — », чтобы не получалось «Ближайший отель — отель …».
            Dim nearestType As String = ""
            If Not String.IsNullOrEmpty(ResolvedNearestHotelType) Then
                nearestType = H(ResolvedNearestHotelType.Trim().ToLowerInvariant()) & " "
            End If
            ' То же расстояние, что видно в карточке: от ориентира страницы по Haversine,
            ' а не distance_km из SQL (он может отличаться на метр из-за округления).
            Dim nearestDistanceText As String = ""
            If ResolvedNearestLatitude.HasValue AndAlso ResolvedNearestLongitude.HasValue Then
                nearestDistanceText = FormatCenterDistance(ResolvedNearestLatitude.Value, ResolvedNearestLongitude.Value)
            End If
            If String.IsNullOrEmpty(nearestDistanceText) Then
                nearestDistanceText = HotelsFormat.FormatDistance(ResolvedNearestDistanceKm.Value)
            End If
            parts.Add("Ближайший вариант — " & nearestType & H(ResolvedNearestHotelName) & " (" &
                H(nearestDistanceText) & " по прямой, от " &
                FormatPriceWhole(CDbl(ResolvedNearestPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & ").")
        End If

        If ResolvedMinPriceFound.HasValue Then
            Dim cheapest As String = ""
            If Not String.IsNullOrEmpty(ResolvedCheapestHotelType) Then
                cheapest = H(ResolvedCheapestHotelType.ToLowerInvariant())
                If Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                    cheapest &= " «" & H(ResolvedCheapestHotelName) & "»"
                End If
            ElseIf Not String.IsNullOrEmpty(ResolvedCheapestHotelName) Then
                cheapest = "«" & H(ResolvedCheapestHotelName) & "»"
            End If

            Dim cheapestOutsideCentre As Boolean = ResolvedMinPrice3KmFound.HasValue AndAlso
                ResolvedMinPriceFound.Value < ResolvedMinPrice3KmFound.Value
            Dim outsideNote As String = If(cheapestOutsideCentre, " Вариант дешевле, чем в центральной зоне (дальше 3 км от центра).", "")
            Dim quickSortLink As String = ""
            Dim cheapestOnPage As Boolean = MailPageItems IsNot Nothing AndAlso
                MailPageItems.Any(Function(h) h IsNot Nothing AndAlso
                    String.Equals(h.Name, ResolvedCheapestHotelName, StringComparison.OrdinalIgnoreCase))
            If Not cheapestOnPage AndAlso CurrentSortKey() <> "price_asc" Then
                ' Самый дешёвый вариант может быть на следующих страницах (при умолчании
                ' «Ближе»). Даём быстрый переход к сортировке «Дешевле» и якорю на счётчик
                ' результатов, не заставляя искать его вручную.
                Dim sortHref As String = SortOptionUrl("price_asc") & "#lblPageInfo"
                quickSortLink = " <a class=""landing-seo-sort-link"" rel=""nofollow"" href=""" &
                                H(sortHref) & """>Показать по сортировке «Дешевле»</a>."
            End If
            If cheapest.Length > 0 Then
                parts.Add("Самый бюджетный вариант в подборке — " & cheapest & " от " &
                    FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & "." & outsideNote & quickSortLink)
            Else
                parts.Add("Самый бюджетный вариант в подборке — от " &
                    FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() & "." & outsideNote & quickSortLink)
            End If
        End If

        If ResolvedAverageRating.HasValue Then
            parts.Add("Средний рейтинг объектов " &
                If(ResolvedMallId > 0, "рядом с ТЦ", "в подборке") & " — " &
                ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " из 5.")
        End If

        Return String.Join(" ", parts)
    End Function

    Protected Function LandingSeoParagraphs() As List(Of String)
        If _landingSeoParagraphs IsNot Nothing Then
            Return _landingSeoParagraphs
        End If

        _landingSeoParagraphs = New List(Of String)

        Dim liveSummary As String = BuildLiveSeoSummary()
        If liveSummary.Length > 0 Then
            _landingSeoParagraphs.Add(liveSummary)
            Return _landingSeoParagraphs
        End If

        Dim place As String = ""
        Dim nearPlace As String = ""
        Dim placeHasCity As Boolean = False

        If ResolvedStreetId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedStreetNamePred) Then
            ' Если на самой улице гостиниц нет — и видимый сниппет под h1 пишет
            ' «рядом с … улицей» (как title/description), а не «на … улице».
            If StreetMatchedHotels.Count = 0 Then
                place = "рядом с " & StreetNameForNearTitle()
            Else
                place = H(ResolvedStreetNamePred)
            End If
            nearPlace = "рядом с этой улицей"
        ElseIf ResolvedMetroId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedMetroName) Then
            place = "рядом с метро " & H(ResolvedMetroName)
            nearPlace = "рядом с этой станцией метро"
        ElseIf ResolvedVokId > 0 Then
            If Not String.IsNullOrEmpty(ResolvedVokNamePred) Then
                place = "рядом с " & H(ResolvedVokNamePred)
            ElseIf Not String.IsNullOrEmpty(ResolvedVokName) Then
                place = "рядом с " & H(ResolvedVokName)
            End If
            nearPlace = If(ResolvedVokType = 2, "рядом с этим аэропортом", "рядом с этим вокзалом")
        ElseIf ResolvedStationId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedStationName) Then
            Dim stationCategory As String = CategoryForSentence(ResolvedStationCategory)

            place = GeoPlacePhrase()
            If String.IsNullOrEmpty(place) Then
                Dim stationKind As String = CategoryInInstrumental(stationCategory)
                If Not String.IsNullOrEmpty(stationKind) Then
                    place = "рядом с " & H(stationKind)
                    If Not String.Equals(ResolvedStationName, stationCategory, StringComparison.OrdinalIgnoreCase) Then
                        place &= " " & H(ResolvedStationName)
                    End If
                Else
                    place = "рядом с " & H(ResolvedStationName)
                End If
            End If

            nearPlace = If(stationCategory.IndexOf("автостанц", StringComparison.OrdinalIgnoreCase) >= 0,
                           "рядом с этой автостанцией", "рядом с этим автовокзалом")
        ElseIf ResolvedDistrictId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedDistrictName) Then
            place = H(DistrictWhereText(ResolvedDistrictName))
            nearPlace = "в этом районе"
        ElseIf ResolvedVetkaId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedVetkaName) Then
            ' Линия метро — как в заголовке: «рядом с … линией метро».
            If Not String.IsNullOrEmpty(ResolvedVetkaNamePred) Then
                place = "рядом с " & H(ResolvedVetkaNamePred) & " линией метро"
            Else
                place = "рядом с линией метро " & H(ResolvedVetkaName)
            End If
            nearPlace = "рядом с этой линией метро"
        ElseIf ResolvedAgencyId > 0 AndAlso Not String.IsNullOrEmpty(ResolvedAgencyName) Then
            ' Госучреждения: категорию пишем в скобках как есть — общая таблица склонений
            ' даёт для «министерства» неверную форму «министерствой».
            Dim agencyCategory As String = CategoryForSentence(ResolvedAgencyCategory)
            If Not String.IsNullOrEmpty(ResolvedAgencyNameInstr) Then
                place = "рядом с " & H(ResolvedAgencyNameInstr) & CategoryInBrackets(agencyCategory)
            Else
                place = "рядом с " & H(ResolvedAgencyName) & CategoryInBrackets(agencyCategory)
            End If
            nearPlace = "рядом с этим учреждением"
        ElseIf Not String.IsNullOrEmpty(PlaceNearPhrase()) Then
            ' Объектные лендинги: «рядом с …» — категория объекта в творительном падеже
            ' перед названием (или в скобках после падежа названия) — как в заголовке.
            place = PlaceNearPhrase()
            nearPlace = "рядом с этим местом"
        ElseIf IsPlainCityLanding() AndAlso Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            ' Городской лендинг: «…о гостиницах в Москве всех ценовых категорий…».
            place = H(ResolvedCityNamePred)
            nearPlace = "в этом городе"
            placeHasCity = True
        End If

        If String.IsNullOrEmpty(place) OrElse String.IsNullOrEmpty(nearPlace) Then
            Return _landingSeoParagraphs
        End If

        ' Геообъект (рядом с чем) выделяем жирным только в видимом сниппете:
        ' <strong> вокруг place, а уточнение города — уже за тегом.
        Dim placeHtml As String = "<strong>" & place & "</strong>"

        If Not placeHasCity AndAlso Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            placeHtml &= " " & H(ResolvedCityNamePred)
        End If

        _landingSeoParagraphs.Add(
            "На hotel24.ru собраны гостиницы, мини-отели, хостелы и апартаменты " &
            "всех ценовых категорий " & placeHtml & ".")

        _landingSeoParagraphs.Add(
            "Сравнивайте актуальные цены, изучайте фотографии номеров и читайте отзывы " &
            "гостей, чтобы выбрать подходящий вариант.")

        _landingSeoParagraphs.Add(
            "Большинство отелей предлагают бронирование с бесплатной отменой в любой момент.")

        Return _landingSeoParagraphs
    End Function

    ''' <summary>
    ''' Резервная строка под заголовком на лендинге вокзала или аэропорта. Основной блок
    ''' из трёх абзацев собирает LandingSeoParagraphs.
    '''
    ''' Раньше сюда шёл готовый текст из справочника (vok.snipet, см. VokSnipetLine). Теперь
    ''' строка собирается здесь по единому шаблону, поэтому она одинаковая у всех вокзалов и
    ''' аэропортов и не зависит от того, заполнена колонка в БД или нет.
    '''
    ''' Название берётся из vok.vok_pred_back — той же колонки, на которой стоят
    ''' заголовки. Она хранит творительный падеж БЕЗ предлога ("Казанским вокзалом",
    ''' "Московским аэропортом Шереметьево"), поэтому предлог ("рядом с", "на") должен
    ''' добавлять тот, кто собирает фразу.
    '''
    ''' Если колонка пуста, откатываемся на "рядом с {название}" в именительном падеже.
    ''' Грамматически это хуже ("рядом с Ленинградский вокзал"), но лучше, чем строка с
    ''' дыркой на месте названия.
    '''
    ''' Результат экранируется на месте вывода (H(GetHeroSnippetLine()) в Landing.aspx),
    ''' поэтому здесь возвращается обычный текст.
    ''' </summary>
    Private Function BuildVokSnippetLine() As String
        Dim place As String
        If Not String.IsNullOrEmpty(ResolvedVokNamePred) Then
            place = "Гостиницы " & ResolvedVokNamePred
        ElseIf Not String.IsNullOrEmpty(ResolvedVokName) Then
            place = "Гостиницы рядом с " & ResolvedVokName
        Else
            Return ""
        End If

        Dim cityPart As String = ""
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            cityPart = " в городе " & ResolvedCityName
        End If

        Return place & cityPart &
            " удобны для поездок без лишних переездов. Рядом транспорт и инфраструктура. " &
            "Ознакомьтесь с отзывами и забронируйте онлайн."
    End Function

    ''' <summary>
    ''' Резервная строка под заголовком на лендинге станции метро. Основной текст собирает
    ''' LandingSeoParagraphs; эта ветка нужна, если по какой-то причине нет названия станции.
    '''
    ''' Прежний текст («hotel24.ru — это доступ к информации о гостиницах рядом с метро N
    ''' всех ценовых категорий…») владелец попросил переписать. Он начинался с названия
    ''' сайта, ничего не обещал и слово в слово повторялся на тысячах страниц станций —
    ''' поисковику такой текст не говорит о странице ничего, а человеку не отвечает ни на
    ''' один вопрос.
    '''
    ''' Что в новом. Первая фраза — зачем вообще жильё у метро (дорога по городу без машины
    ''' и пробок), и это единственное общее место: оно верно для любой станции. Вторая —
    ''' ЖИВЫЕ цифры этой самой выдачи: сколько гостиниц нашлось рядом и от какой цены. Они
    ''' разные у каждой станции и меняются вместе со страницей, так что двух одинаковых
    ''' сниппетов больше нет. Третья — что с этим делать.
    '''
    ''' Цифры те же, что стоят в описании страницы (GetPageDescription) и видны в выдаче
    ''' ниже по странице, — расхождения с содержимым быть не может. Поиск не отработал или
    ''' ничего не нашёл — вместо цифр остаётся перечисление типов жилья, и фраза всё равно
    ''' грамотная.
    '''
    ''' Падежи не выдумываются: город берётся готовой формой city.city_pred (она уже с
    ''' предлогом — "в Москве"), а нет её в справочнике — выйдет "в городе Москва", см.
    ''' CityInPrepositional. Станцию склонять не надо: слово "метро" не склоняется, а
    ''' название остаётся в именительном, и колонки с падежом у таблицы metro всё равно нет.
    '''
    ''' Результат экранируется на месте вывода (H(GetHeroSnippetLine()) в Landing.aspx),
    ''' поэтому здесь возвращается обычный текст: CityInPrepositional зовётся с False, а
    ''' цифры собираются из тех же PluralHotelsCount/MoneyNumber, что и везде, — они без
    ''' разметки. SearchResultFacts для этого не годится: там куски уже прогнаны через H(),
    ''' и в этой строке они прошли бы экранирование дважды.
    ''' </summary>
    Private Function BuildMetroSnippetLine() As String
        If String.IsNullOrEmpty(ResolvedMetroName) Then
            Return ""
        End If

        ' Фраза намеренно НЕ повторяет h1 слово в слово ("Гостиницы рядом с метро N в
        ' городе"): сниппет стоит прямо под заголовком, и дословный повтор там не говорит
        ' читателю ничего нового.
        Dim lead As String = "Остановиться у метро " & ResolvedMetroName & CityInPrepositional(False) &
            " удобно: от станции доберётесь куда нужно по городу, без машины и пробок."

        ' Ветка и соседние станции — просил владелец. Пусто, когда станции нет в списке
        ' города или у неё не заполнены координаты: выдумывать линию и соседей нельзя.
        '
        ' Названия соседних станций — ссылки на их лендинги, и в текст они встать не могут:
        ' сниппет экранируется целиком, и разметка показалась бы человеку тегами. Поэтому
        ' здесь стоит метка MetroNeighboursToken, а саму разметку ставит на её место
        ' HeroSnippetHtml — уже после экранирования.
        Dim lineAndNeighbours As String = MetroLineSentence()

        If MetroNeighboursHtml().Length > 0 Then
            lineAndNeighbours &= MetroNeighboursToken
        End If

        Dim offer As String = "Поблизости есть отели, мини-отели, хостелы и апартаменты."

        If ResolvedHotelsFoundCount > 0 Then
            offer = "Рядом — " & HotelsFormat.PluralHotelsCount(ResolvedHotelsFoundCount)

            If ResolvedMinPriceFound.HasValue AndAlso ResolvedMinPriceFound.Value > 0 Then
                offer &= ", цены от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) &
                         " " & PriceFilterCurrencySymbol()
            End If

            offer &= ": отели, мини-отели, хостелы и апартаменты."
        End If

        Return lead & lineAndNeighbours & " " & offer &
            " Сравните цены, посмотрите фотографии и отзывы гостей, забронируйте онлайн."
    End Function

    ''' <summary>
    ''' Ветка станции — первой добавкой к сниппету лендинга метро (просил владелец).
    '''
    ''' Данные берутся из того же списка станций города, который уже загружен для модалки
    ''' выбора места (AvailableMetroStations = HotelsDb.GetMetroStationsForCity, с памятью
    ''' приложения). Своего запроса к базе здесь нет.
    '''
    ''' Названия линий лежат в vetka.vetka и приходят по-разному: где-то "Сокольническая",
    ''' где-то "Сокольническая линия". Поэтому слово "линия" дописывается, только если его
    ''' в названии ещё нет. Склонять не пытаемся: конструкция через тире ("Станция
    ''' Боровицкая — Сокольническая линия") грамотна при любом содержимом справочника, а
    ''' падеж по названию из базы угадать нечем.
    '''
    ''' Если линия уже названа в самом имени станции ("Арбатская (Филевская линия)" — такие
    ''' имена в справочнике есть, см. MetroStation.Slug), предложение пропускается:
    ''' повторять то же самое через тире незачем.
    '''
    ''' Обычный текст, без разметки: он идёт внутрь сниппета, который экранируется целиком.
    ''' </summary>
    Private Function MetroLineSentence() As String
        Dim here As HotelsDb.MetroStation = CurrentMetroStation()

        If here Is Nothing OrElse String.IsNullOrEmpty(ResolvedMetroName) Then
            Return ""
        End If

        Dim lineName As String = If(here.LineName, "").Trim()

        If lineName.Length = 0 OrElse
           ResolvedMetroName.IndexOf(lineName, StringComparison.OrdinalIgnoreCase) >= 0 Then
            Return ""
        End If

        If lineName.IndexOf("лини", StringComparison.OrdinalIgnoreCase) < 0 AndAlso
           lineName.IndexOf("ветк", StringComparison.OrdinalIgnoreCase) < 0 Then
            lineName &= " линия"
        End If

        Return " Станция " & ResolvedMetroName & " — " & lineName & "."
    End Function

    ''' <summary>
    ''' Станция этого лендинга в списке станций города. Nothing — станции в списке нет
    ''' (город у неё другой или справочник её не отдал), и тогда ни ветки, ни соседей мы о
    ''' ней не знаем и ничего не пишем.
    ''' </summary>
    Private Function CurrentMetroStation() As HotelsDb.MetroStation
        If ResolvedMetroId <= 0 OrElse AvailableMetroStations Is Nothing Then
            Return Nothing
        End If

        Return AvailableMetroStations.FirstOrDefault(Function(m) m.StationId = ResolvedMetroId)
    End Function

    ''' <summary>
    ''' Метка на месте предложения о соседних станциях. Сам сниппет экранируется целиком
    ''' (H(GetHeroSnippetLine()) в HeroSnippetHtml), а в предложении — ссылки, и встань они
    ''' в текст, человек увидел бы теги. Поэтому в тексте стоит метка, а разметку на её
    ''' место ставит HeroSnippetHtml уже ПОСЛЕ экранирования.
    '''
    ''' Из скобок и латиницы: H() такую строку не меняет, и после экранирования метка
    ''' остаётся собой. Показаться человеку она не может: в текст её кладут только когда
    ''' разметка непустая, а меняет её тот же HeroSnippetHtml.
    ''' </summary>
    Private Const MetroNeighboursToken As String = "[[metro-neighbours]]"

    ''' <summary>Готовая разметка предложения о соседях: считается один раз за отрисовку —
    ''' её спрашивают дважды (текст сниппета и подстановка в HeroSnippetHtml).</summary>
    Private MetroNeighboursHtmlCache As String = Nothing

    Private Function MetroNeighboursHtml() As String
        If MetroNeighboursHtmlCache Is Nothing Then
            MetroNeighboursHtmlCache = BuildMetroNeighboursHtml()
        End If

        Return MetroNeighboursHtmlCache
    End Function

    ''' <summary>
    ''' Ближайшие станции со ссылками на их лендинги — вторая добавка к сниппету лендинга
    ''' метро (просил владелец).
    '''
    ''' Соседи — БЛИЖАЙШИЕ по прямой (HaversineDistanceKm), не дальше NearbyMetroMaxKm и не
    ''' больше NearbyMetroCount штук. Именно ближайшие, а не соседние по ветке: порядка
    ''' станций на линии в справочнике нет, а выдумывать его нельзя. У пересадочного узла в
    ''' списке окажутся станции того же узла — так оно и на местности.
    '''
    ''' Станции без координат в справочнике встречаются (см. LEFT JOIN и TryReadDouble в
    ''' GetMetroStationsForCity) — такие пропускаем: расстояние до них неизвестно. Нет
    ''' координат у самой станции — предложения не будет вовсе.
    '''
    ''' Отдаёт ГОТОВУЮ РАЗМЕТКУ: название станции и адрес экранируются здесь же, как в
    ''' WeekendInviteHtml и по той же причине — перепутать порядок экранирования в этом
    ''' файле легко, и Html в имени об этом предупреждает.
    ''' </summary>
    Private Function BuildMetroNeighboursHtml() As String
        Dim here As HotelsDb.MetroStation = CurrentMetroStation()

        If here Is Nothing OrElse here.Latitude = 0 OrElse here.Longitude = 0 Then
            Return ""
        End If

        Dim neighbours = AvailableMetroStations.
            Where(Function(m) m.StationId <> here.StationId AndAlso
                              Not String.IsNullOrEmpty(m.StationName) AndAlso
                              m.Latitude <> 0 AndAlso m.Longitude <> 0).
            Select(Function(m) New With {
                .Station = m,
                .Km = HotelsDb.HaversineDistanceKm(here.Latitude, here.Longitude,
                                                   m.Latitude, m.Longitude)
            }).
            Where(Function(x) x.Km <= NearbyMetroMaxKm).
            OrderBy(Function(x) x.Km).
            Take(NearbyMetroCount).
            ToList()

        If neighbours.Count = 0 Then
            Return ""
        End If

        Dim items As New List(Of String)()

        For Each item In neighbours
            items.Add("<a href=""" & MetroStationHref(item.Station) & """>" &
                      H(item.Station.StationName) & "</a> (" &
                      H(HotelsFormat.FormatDistance(item.Km)) & ")")
        Next

        Return " Ближайшие станции — " & JoinWithAnd(items) & "."
    End Function

    ''' <summary>
    ''' Адрес лендинга станции — тот же способ сборки, что в каталоге метро
    ''' (Metro.aspx.vb, MetroHref), и по той же причине: слаг берём из metro.metro2, а не
    ''' считаем Slugify на лету. У станций с уточнением линии в названии ("Арбатская
    ''' (Филевская линия)") эти два способа дают РАЗНЫЕ строки, и ссылка со слагом от
    ''' Slugify отвечает 404 (подтверждено на живой ссылке из каталога). Slugify остаётся
    ''' запасным вариантом, когда metro2 у станции пустой.
    ''' </summary>
    Private Function MetroStationHref(station As HotelsDb.MetroStation) As String
        Dim slug As String = If(Not String.IsNullOrEmpty(station.Slug),
                                station.Slug, HotelsFormat.Slugify(station.StationName))

        Return H("/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" &
                 ResolvedCityId.ToString(CultureInfo.InvariantCulture) &
                 "/metro/" & HttpUtility.UrlPathEncode(slug) & "/" &
                 station.StationId.ToString(CultureInfo.InvariantCulture))
    End Function

    Private _metroTransfersLoaded As Boolean = False
    Private _metroTransferStations As List(Of HotelsDb.MetroStation) = Nothing

    Private Function CurrentMetroStationInfo() As HotelsDb.MetroStation
        If ResolvedMetroId <= 0 OrElse AvailableMetroStations Is Nothing Then Return Nothing
        Return AvailableMetroStations.FirstOrDefault(Function(s) s.StationId = ResolvedMetroId)
    End Function

    ''' <summary>В пересадках участвуют только линии метро: МЦД, МЦК и монорельс не считаем «другой линией метро».</summary>
    Private Function IsMetroInterchangeLine(station As HotelsDb.MetroStation) As Boolean
        If station Is Nothing Then Return False
        Dim lineName As String = If(station.LineName, "").Trim()
        If lineName.Length = 0 Then Return False
        If lineName.IndexOf("МЦД", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
           lineName.IndexOf("МЦК", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
           lineName.IndexOf("Центральное Кольцо", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
           lineName.IndexOf("Монорельс", StringComparison.OrdinalIgnoreCase) >= 0 Then Return False
        Return True
    End Function

    Private Function MetroStationHasTransitId(station As HotelsDb.MetroStation, otherStationId As Integer) As Boolean
        If station Is Nothing OrElse String.IsNullOrEmpty(station.TransitIds) Then Return False
        For Each piece As String In station.TransitIds.Split(","c)
            Dim parsed As Integer
            If Integer.TryParse(piece.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) AndAlso
               parsed = otherStationId Then Return True
        Next
        Return False
    End Function

    ''' <summary>
    ''' Другие станции пересадочного узла текущей станции (Москва и Санкт-Петербург).
    ''' Источник — metro.transit; берём компоненту связанных станций, чтобы в узле из
    ''' трёх станций каждая ссылалась на две остальные. Метро-линии определяются по
    ''' названию ветки (без МЦД/МЦК/монорельса).
    '''
    ''' В данных есть битые односторонние id и неверные координаты у части узлов:
    ''' встречная связь transit считаем надёжной и без проверки геометрии (например,
    ''' Площадь Александра Невского I↔II), одностороннюю принимаем только если станции
    ''' действительно не дальше 1 км друг от друга (так ловим Баррикадную↔Краснопресненскую
    ''' и отсекаем мусорную ссылку у Баррикадной на Красногвардейскую).
    ''' </summary>
    Private Function GetMetroTransferStations() As List(Of HotelsDb.MetroStation)
        If _metroTransfersLoaded Then Return _metroTransferStations
        _metroTransfersLoaded = True
        _metroTransferStations = New List(Of HotelsDb.MetroStation)()

        If ResolvedCityId <> 1 AndAlso ResolvedCityId <> 2 Then Return _metroTransferStations
        Dim current As HotelsDb.MetroStation = CurrentMetroStationInfo()
        If current Is Nothing OrElse Not IsMetroInterchangeLine(current) Then Return _metroTransferStations
        If AvailableMetroStations Is Nothing Then Return _metroTransferStations

        Dim seen As New HashSet(Of Integer) From {current.StationId}
        Dim queue As New Queue(Of HotelsDb.MetroStation)()
        queue.Enqueue(current)
        While queue.Count > 0
            Dim fromStation As HotelsDb.MetroStation = queue.Dequeue()
            For Each candidate As HotelsDb.MetroStation In AvailableMetroStations
                If candidate Is Nothing OrElse candidate.StationId = fromStation.StationId Then Continue For
                If seen.Contains(candidate.StationId) OrElse candidate.LineId = fromStation.LineId Then Continue For
                If Not IsMetroInterchangeLine(candidate) Then Continue For

                Dim fromHas As Boolean = MetroStationHasTransitId(fromStation, candidate.StationId)
                Dim candidateHas As Boolean = MetroStationHasTransitId(candidate, fromStation.StationId)
                If Not fromHas AndAlso Not candidateHas Then Continue For
                If Not (fromHas AndAlso candidateHas) Then
                    Dim distanceKm As Double = HotelsDb.HaversineDistanceKm(
                        fromStation.Latitude, fromStation.Longitude, candidate.Latitude, candidate.Longitude)
                    If distanceKm > 1.0 Then Continue For
                End If

                seen.Add(candidate.StationId)
                queue.Enqueue(candidate)
            Next
        End While

        _metroTransferStations = AvailableMetroStations.
            Where(Function(s) seen.Contains(s.StationId) AndAlso s.StationId <> current.StationId).
            OrderBy(Function(s) If(s.LineName, "").Trim()).
            ThenBy(Function(s) s.StationId).ToList()
        Return _metroTransferStations
    End Function

    Private Function MetroLineLabel(station As HotelsDb.MetroStation) As String
        If station Is Nothing Then Return ""
        Dim text As String = If(station.LineName, "").Trim()
        If text.Length = 0 Then Return ""
        If text.EndsWith("линия", StringComparison.OrdinalIgnoreCase) Then Return text
        Return text & " линия"
    End Function

    ''' <summary>Убирает готовую приписку линии в скобках, чтобы не получить её дважды рядом с подписью ветки.</summary>
    Private Function MetroStationNameWithoutLineSuffix(value As String) As String
        Dim text As String = If(value, "").Trim()
        If text.Length = 0 Then Return ""
        Dim shortened As String = Regex.Replace(text, "\s*\([^()]+\)\s*$", "").Trim()
        Return If(shortened.Length > 0, shortened, text)
    End Function

    ''' <summary>
    ''' Название станции для title/H1/description/FAQ. У пересадочной станции к названию
    ''' добавляется линия (например, «Баррикадная (Таганско-Краснопресненская линия)»):
    ''' соседние станции узла с разными названиями и линиями не выглядят дублями.
    ''' Обычная, не узловая станция остаётся как была — без длинного хвоста.
    ''' </summary>
    Private Function MetroPageSubjectPlain() As String
        Dim baseName As String = If(ResolvedMetroName, "").Trim()
        If baseName.Length = 0 Then Return ""
        If GetMetroTransferStations().Count > 0 Then
            Dim current As HotelsDb.MetroStation = CurrentMetroStationInfo()
            If current IsNot Nothing Then
                Dim shortName As String = MetroStationNameWithoutLineSuffix(If(current.StationName, baseName))
                Dim lineLabel As String = MetroLineLabel(current)
                If shortName.Length > 0 AndAlso lineLabel.Length > 0 Then
                    Return shortName & " (" & lineLabel & ")"
                End If
            End If
        End If
        Return baseName
    End Function

    ''' <summary>Цветной блок под H1: текущая линия и прямые ссылки на станции пересадки.</summary>
    Protected Function MetroInterchangeHtml() As String
        If ResolvedMetroId <= 0 Then Return ""
        Dim transfers As List(Of HotelsDb.MetroStation) = GetMetroTransferStations()
        If transfers.Count = 0 Then Return ""
        Dim current As HotelsDb.MetroStation = CurrentMetroStationInfo()
        If current Is Nothing Then Return ""

        Dim sb As New StringBuilder()
        sb.Append("<div class=""metro-interchange"">")
        sb.Append("<span class=""metro-interchange-item""><span class=""metro-line-dot"" style=""background: ")
        sb.Append(H(If(current.LineCss, "#94a3b8"))).Append("""></span>")
        sb.Append(H(MetroLineLabel(current))).Append("</span>")
        For Each transfer As HotelsDb.MetroStation In transfers
            Dim href As String = MetroStationHref(transfer)
            Dim transferName As String = MetroStationNameWithoutLineSuffix(transfer.StationName)
            Dim transferLine As String = MetroLineLabel(transfer)
            sb.Append("<span class=""metro-interchange-sep"" aria-hidden=""true"">·</span>")
            sb.Append("<a class=""metro-interchange-item metro-interchange-transfer"" href=""").Append(href).Append(""">")
            sb.Append("<span class=""metro-line-dot"" style=""background: ")
            sb.Append(H(If(transfer.LineCss, "#94a3b8"))).Append("""></span>Пересадка на м. ")
            sb.Append(H(transferName))
            If transferLine.Length > 0 Then sb.Append(" (").Append(H(transferLine)).Append(")")
            sb.Append("</a>")
        Next
        sb.Append("</div>")
        Return sb.ToString()
    End Function
    Private Const NearbyMetroCount As Integer = 3
    Private Const NearbyMetroMaxKm As Double = 3.0

    ''' <summary>
    ''' Строка под заголовком на лендинге музея и научного центра.
    '''
    ''' Когда у справочника есть колонка с творительным падежом (science.name_tvor,
    ''' подтверждена пользователем; у museums проверяется через HotelsDb.HasTableColumn),
    ''' строка идёт в том же виде, что у вокзалов: "Гостиницы рядом с Институтом
    ''' океанологии в городе Москва…".
    '''
    ''' Колонки нет или значение пустое — падежа взять неоткуда, и тогда предложение
    ''' перестраивается так, что название становится подлежащим и остаётся в именительном:
    ''' "Третьяковская галерея, город Москва. Гостиницы рядом — …". Это не украшение, а
    ''' единственный способ не написать "рядом с Третьяковская галерея". Подстановка
    ''' слова-типа ("рядом с музеем «Третьяковская галерея»") грамматику чинит, но читается
    ''' казённо, а у названий, начинающихся со слова "Музей", ещё и задваивает его.
    '''
    ''' Запасной вариант проверен на "Третьяковская галерея", "Музей современного
    ''' искусства", "Институт океанологии", "Научный центр РАН".
    '''
    ''' Результат экранируется на месте вывода (H(GetHeroSnippetLine()) в Landing.aspx),
    ''' поэтому здесь возвращается обычный текст.
    ''' </summary>
    ''' <summary>
    ''' Заголовок лендинга музея или научного центра.
    '''
    ''' Есть творительный падеж (name_tvor) — пишем "Гостиницы рядом с Институтом
    ''' океанологии". Нет — падежа взять неоткуда, и тогда меняется сама конструкция:
    ''' "Гостиницы рядом: Институт океанологии". Двоеточие тем и хорошо, что после него
    ''' название стоит в именительном законно, и заголовок остаётся грамотным при любом
    ''' содержимом справочника.
    '''
    ''' В museums колонка есть, но заполнена не у всех записей (подтверждено запросом
    ''' пользователя: ... from museums where name_tvor is null), так что запасная ветка —
    ''' не теоретическая.
    ''' </summary>
    ''' <summary>
    ''' Тип объекта в творительном падеже, ВМЕСТЕ С ПРЕДЛОГОМ: "Аквапарк" -> "с аквапарком",
    ''' "Стадион" -> "со стадионом".
    '''
    ''' Почему таблица, а не правило. Правила тут нет ни на падеж, ни на предлог.
    ''' По падежу: "бассейн" -> "бассейном", но "баня" -> "баней", "пещера" -> "пещерой",
    ''' "кафе" и "АЗС" не склоняются вовсе, а "спортивный, тренажёрный зал" требует
    ''' согласования двух прилагательных. По предлогу: перед скоплением согласных нужно
    ''' "со" ("со стадионом", "со спа-салоном", "со спортивным комплексом"), а перед
    ''' "соляной пещерой" и "сауной" — обычное "с", потому что там после с идёт гласная.
    ''' Любой алгоритм на окончаниях ошибётся, и ошибка попадёт в title, то есть в выдачу.
    '''
    ''' Предлог лежит в таблице, а не подставляется в коде, по той же причине: иначе
    ''' правило "со" пришлось бы угадывать, а угадывать нечего — типов конечное число, и
    ''' они известны.
    '''
    ''' Набор НЕ выдуман: это ровно те значения, которые владелец выбрал из json_ таблицы
    ''' aquapark (SELECT DISTINCT по $.properties.CompanyMetaData.Categories — 37 строк,
    ''' от "Аквапарк" на 422 объекта до единичных).
    '''
    ''' Намеренно пропущены категории, которые типом МЕСТА не являются и в фразу "гостиницы
    ''' рядом с…" не встают: "Детские игрушки и игры", "Организация и проведение детских
    ''' праздников", "Строительство и монтаж бассейнов, аквапарков", "Отдых на ферме",
    ''' "Экскурсии" (у последней и класс пустой). Для них остаётся прежний заголовок.
    ''' </summary>
    Private Shared ReadOnly CategoryInstrumentalForms As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"Аквапарк", "с аквапарком"},
        {"Бассейн", "с бассейном"},
        {"Развлекательный центр", "с развлекательным центром"},
        {"Баня", "с баней"},
        {"Спа-салон", "со спа-салоном"},
        {"Пляж", "с пляжем"},
        {"Сауна", "с сауной"},
        {"Спортивный, тренажёрный зал", "со спортивным, тренажёрным залом"},
        {"Ресторан", "с рестораном"},
        {"Кафе", "с кафе"},
        {"Парк аттракционов", "с парком аттракционов"},
        {"Спортивно-развлекательный центр", "со спортивно-развлекательным центром"},
        {"Фитнес-клуб", "с фитнес-клубом"},
        {"Парк культуры и отдыха", "с парком культуры и отдыха"},
        {"Спортивный комплекс", "со спортивным комплексом"},
        {"Соляная пещера", "с соляной пещерой"},
        {"АЗС", "с АЗС"},
        {"Аттракцион", "с аттракционом"},
        {"Банкетный зал", "с банкетным залом"},
        {"Боулинг-клуб", "с боулинг-клубом"},
        {"Дельфинарий", "с дельфинарием"},
        {"Зоопарк", "с зоопарком"},
        {"Каток", "с катком"},
        {"Кинотеатр", "с кинотеатром"},
        {"Концертный зал", "с концертным залом"},
        {"Мотодром", "с мотодромом"},
        {"Оздоровительный центр", "с оздоровительным центром"},
        {"Океанариум", "с океанариумом"},
        {"Спортивная база", "со спортивной базой"},
        {"Стадион", "со стадионом"},
        {"Турбаза", "с турбазой"},
        {"Туристический инфоцентр", "с туристическим инфоцентром"}
    }

    ''' <summary>
    ''' Тип объекта в родительном падеже: "Аквапарк" -> "аквапарка", "Баня" -> "бани".
    '''
    ''' Нужен для предложения с адресом в сниппете: "Для посещения бани, особенно если вы
    ''' иногородний, нужно найти место рядом с адресом…" (PlaceAddressSentence). Раньше
    ''' там стояла прошитая строка "аквапарка" — одна на весь раздел, независимо от того,
    ''' что за объект. А в json_ таблицы aquapark лежат далеко не только аквапарки: по
    ''' выборке владельца 422 аквапарка, но ещё 94 бассейна, 27 развлекательных центров,
    ''' 12 бань, 11 спа-салонов, 7 пляжей, 6 саун, стадион, каток, кинотеатр и прочее.
    ''' На странице бани сниппет писал "Для посещения аквапарка".
    '''
    ''' Набор тот же, что у творительного падежа, и по той же причине таблицей, а не
    ''' правилом: "баня" -> "бани", но "сауна" -> "сауны", "пещера" -> "пещеры", а "кафе"
    ''' и "АЗС" не склоняются вовсе.
    ''' </summary>
    Private Shared ReadOnly CategoryGenitiveForms As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"Аквапарк", "аквапарка"},
        {"Бассейн", "бассейна"},
        {"Развлекательный центр", "развлекательного центра"},
        {"Баня", "бани"},
        {"Спа-салон", "спа-салона"},
        {"Пляж", "пляжа"},
        {"Сауна", "сауны"},
        {"Спортивный, тренажёрный зал", "спортивного, тренажёрного зала"},
        {"Ресторан", "ресторана"},
        {"Кафе", "кафе"},
        {"Парк аттракционов", "парка аттракционов"},
        {"Спортивно-развлекательный центр", "спортивно-развлекательного центра"},
        {"Фитнес-клуб", "фитнес-клуба"},
        {"Парк культуры и отдыха", "парка культуры и отдыха"},
        {"Спортивный комплекс", "спортивного комплекса"},
        {"Соляная пещера", "соляной пещеры"},
        {"АЗС", "АЗС"},
        {"Аттракцион", "аттракциона"},
        {"Банкетный зал", "банкетного зала"},
        {"Боулинг-клуб", "боулинг-клуба"},
        {"Дельфинарий", "дельфинария"},
        {"Зоопарк", "зоопарка"},
        {"Каток", "катка"},
        {"Кинотеатр", "кинотеатра"},
        {"Концертный зал", "концертного зала"},
        {"Мотодром", "мотодрома"},
        {"Оздоровительный центр", "оздоровительного центра"},
        {"Океанариум", "океанариума"},
        {"Спортивная база", "спортивной базы"},
        {"Стадион", "стадиона"},
        {"Турбаза", "турбазы"},
        {"Туристический инфоцентр", "туристического инфоцентра"}
    }

    ''' <summary>Тип в родительном падеже или пустая строка, если такого типа в таблице
    ''' нет — тогда вызывающий ставит название раздела, как было до этого.</summary>
    Private Shared Function CategoryGenitive(category As String) As String
        If String.IsNullOrEmpty(category) Then
            Return ""
        End If

        Dim form As String = Nothing

        If CategoryGenitiveForms.TryGetValue(FirstCategoryOnly(category), form) Then
            Return form
        End If

        Return ""
    End Function

    ''' <summary>Предлог с типом в творительном падеже ("с аквапарком") или пустая строка,
    ''' если такого типа в таблице нет.</summary>
    Private Function CategoryInstrumental(category As String) As String
        If String.IsNullOrEmpty(category) Then
            Return ""
        End If

        Dim form As String = Nothing

        If CategoryInstrumentalForms.TryGetValue(FirstCategoryOnly(category), form) Then
            Return form
        End If

        Return ""
    End Function

    ''' <summary>
    ''' Город в предложном падеже с предлогом — " в Сочи". Пустая строка, если города нет.
    '''
    ''' city_pred в справочнике хранится УЖЕ С ПРЕДЛОГОМ ("в Москве"), так в проекте его
    ''' и читают (см. BuildPlainCityTitleBase и LandingSeoParagraphs). Не заполнен —
    ''' остаётся громоздкое "в городе Сочи": это хуже на вид, но верно всегда.
    '''
    ''' escape нужен потому, что в этом файле два разных порядка экранирования, и путать
    ''' их нельзя: заголовки собираются уже экранированными (см. BuildPlaceTitleBase, там
    ''' H() внутри), а сниппет экранируется на месте вывода — H(GetHeroSnippetLine()) в
    ''' Landing.aspx. Экранируй здесь всегда — и город с амперсандом приехал бы в сниппет
    ''' как "&amp;amp;".
    ''' </summary>
    Private Function CityInPrepositional(escape As Boolean) As String
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return " " & If(escape, H(ResolvedCityNamePred), ResolvedCityNamePred)
        End If

        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return " в городе " & If(escape, H(ResolvedCityName), ResolvedCityName)
        End If

        Return ""
    End Function

    ''' <summary>
    ''' Название без ведущего слова-типа: "Аквапарк Карибия" + тип "Аквапарк" -> "Карибия".
    ''' Пустая строка значит "от названия ничего не осталось" — название БЫЛО ровно типом.
    '''
    ''' Нужно затем, чтобы не вышло "рядом с аквапарком «Аквапарк Карибия»".
    '''
    ''' Режем только начало строки и только когда за словом-типом идёт пробел, кавычка,
    ''' запятая, двоеточие или точка. Дефис в этот список НЕ входит, и это важно:
    ''' "Аквапарк-отель Ривьера" — одно слово, а не тип с отделителем, и обрезка по дефису
    ''' давала "рядом с аквапарком «отель Ривьера»".
    ''' </summary>
    Private Function NameWithoutCategoryPrefix(placeName As String, category As String) As String
        If String.IsNullOrEmpty(placeName) Then
            Return ""
        End If

        Dim name As String = placeName.Trim()

        If String.IsNullOrEmpty(category) Then
            Return name
        End If

        ' Сверяем с ПЕРВОЙ категорией, по той же причине, что и везде (FirstCategoryOnly):
        ' название начинается со слова-типа ("Бар 13 Градусов"), а не с пары синонимов.
        Dim kind As String = FirstCategoryOnly(category)

        If kind.Length = 0 OrElse Not name.StartsWith(kind, StringComparison.OrdinalIgnoreCase) Then
            Return name
        End If

        ' Название совпадает с типом целиком — отрезать нечего, и это отдельный случай:
        ' вызывающий пишет заголовок без названия вовсе ("Гостиницы рядом с аквапарком
        ' в Сочи"), а не "с аквапарком «Аквапарк»".
        If name.Length = kind.Length Then
            Return ""
        End If

        Dim nextChar As Char = name(kind.Length)

        If nextChar <> " "c AndAlso nextChar <> Chr(171) AndAlso nextChar <> Chr(34) AndAlso
           nextChar <> ","c AndAlso nextChar <> ":"c AndAlso nextChar <> "."c Then
            Return name
        End If

        Dim rest As String = name.Substring(kind.Length).Trim(" "c, ","c, ":"c, "."c)

        If rest.Length = 0 Then
            Return ""
        End If

        Return rest
    End Function

    ''' <summary>
    ''' Название в кавычках для фразы с типом. Кавычки не ставятся, если название с них уже
    ''' начинается: иначе выйдут кавычки в кавычках.
    '''
    ''' Решение про кавычки принимается по СЫРОМУ названию, а экранирование применяется
    ''' только к нему же, внутри кавычек. Если сделать наоборот — сначала H(), потом
    ''' проверку, — то название, начинающееся с двойной кавычки, приедет как
    ''' "&amp;quot;Лимпопо&amp;quot;", проверка его не узнает и добавит ещё одну пару.
    '''
    ''' Сами кавычки через H() не пропускаются намеренно, они и не нуждаются: escape
    ''' относится к названию, а не к обрамлению. Про два порядка экранирования в этом файле
    ''' — см. CityInPrepositional.
    ''' </summary>
    Private Function QuotedPlaceName(shortName As String, escape As Boolean) As String
        Dim inner As String = If(escape, H(shortName), shortName)

        If shortName.Length = 0 Then
            Return inner
        End If

        If shortName.StartsWith(Chr(171)) OrElse shortName.StartsWith(Chr(34)) Then
            Return inner
        End If

        ' Остаток с МАЛЕНЬКОЙ буквы — не имя собственное, а оборот: "Баня на Пресне" после
        ' отрезания типа даёт "на Пресне", и кавычки вокруг него — брак ("с баней «на
        ' Пресне»"). Без кавычек фраза собирается сама: "с баней на Пресне".
        '
        ' Признак грубый, но верный в нужную сторону: названия заведений в справочнике
        ' пишутся с заглавной, а предлоги и служебные слова — нет.
        If Char.IsLower(shortName(0)) Then
            Return inner
        End If

        Return Chr(171) & inner & Chr(187)
    End Function

    ''' <summary>
    ''' Строка под h1 тем же приёмом, что и заголовок: падеж на типе, название в кавычках.
    '''
    ''' Хвост взят у BuildPlaceSnippetLine слово в слово, и это нарочно: на странице
    ''' аквапарка сниппет не должен читаться иначе, чем на странице музея или вокзала —
    ''' разными у них должны быть факты, а не манера.
    '''
    ''' Категория в скобках здесь НЕ нужна, в отличие от общей ветки: там она поясняла, чем
    ''' объект является, а здесь тип уже стоит в самой фразе — "рядом с аквапарком
    ''' «Карибия» (аквапарк)" было бы маслом масляным.
    '''
    ''' Пустая строка — типа нет в таблице падежей; вызывающий остаётся на общей ветке.
    ''' </summary>
    Private Function BuildSnippetLineWithCategory(placeName As String, category As String) As String
        Dim kindPhrase As String = CategoryInstrumental(category)

        If kindPhrase.Length = 0 OrElse String.IsNullOrEmpty(placeName) Then
            Return ""
        End If

        Dim shortName As String = NameWithoutCategoryPrefix(placeName, category)
        Dim namePart As String = If(shortName.Length = 0, "", " " & QuotedPlaceName(shortName, False))

        Return "Гостиницы рядом " & kindPhrase & namePart & CityInPrepositional(False) &
            " удобны для поездки: транспорт и инфраструктура под рукой." &
            PlaceAddressSentence() &
            " Ознакомьтесь с отзывами и забронируйте онлайн."
    End Function

    ''' <summary>
    ''' Заголовок лендинга, где падеж несёт ТИП объекта, а не его название:
    ''' "Гостиницы рядом с аквапарком «Карибия» в Сочи".
    '''
    ''' Чем это лучше прежнего BuildPlaceTitleBase. Там падеж брался из справочника
    ''' (name_tvor), а его у aquapark нет вовсе — заголовок выходил "Гостиницы рядом:
    ''' Аквапарк Карибия", без города и с двоеточием вместо живой фразы. Здесь падеж
    ''' берёт на себя тип, которого в справочнике и не нужно: он известен из json_, а
    ''' название остаётся в кавычках в именительном — законно при любом содержимом
    ''' справочника.
    '''
    ''' Название, совпадающее с типом целиком ("Аквапарк"), в заголовок не идёт: выйдет
    ''' "Гостиницы рядом с аквапарком в Сочи". Это честнее, чем "с аквапарком «Аквапарк»",
    ''' а различать такие страницы внутри города остаётся району (AreaSuffix).
    '''
    ''' Типа нет в таблице падежей (или категории у объекта нет вовсе) — возвращаем пустую
    ''' строку, и вызывающий остаётся на прежней формулировке. Так нововведение не может
    ''' испортить заголовок там, где падежа мы не знаем.
    ''' </summary>
    Private Function BuildPlaceTitleWithCategory(placeName As String, category As String) As String
        Dim kindPhrase As String = CategoryInstrumental(category)

        If kindPhrase.Length = 0 OrElse String.IsNullOrEmpty(placeName) Then
            Return ""
        End If

        Dim shortName As String = NameWithoutCategoryPrefix(placeName, category)
        Dim namePart As String = If(shortName.Length = 0, "", " " & QuotedPlaceName(shortName, True))

        Return "Гостиницы рядом " & kindPhrase & namePart &
               CityInPrepositional(True) & AreaSuffix()
    End Function

    ''' <summary>
    ''' Заголовок страницы автовокзала: "Гостиницы рядом с Автовокзалом — Казань,
    ''' улица Девятаева, 15".
    '''
    ''' Зачем. Названия автовокзалов в справочнике почти не различаются: половина
    ''' записей так и называется — "Автовокзал", ещё часть "Центральный автовокзал".
    ''' Заголовок без адреса получался одинаковым у сотен страниц в разных городах, а
    ''' одинаковый title — это для поисковика признак дублей, и в выдачу он берёт одну
    ''' страницу из всей группы.
    '''
    ''' Адрес прогоняется через тот же FormatHotelAddress, что и адреса в карточках: из
    ''' него убираются страна, область и район — в заголовке нужен ориентир, а не
    ''' почтовая строка целиком.
    '''
    ''' Адреса в справочнике нет — ставим хотя бы город (CityInPrepositional): он тоже
    ''' различает "Автовокзал в Казани" и "Автовокзал в Сочи", а без него заголовки
    ''' остались бы близнецами.
    '''
    ''' Категория объекта добавляется к названию — решение владельца, тем же приёмом, что
    ''' у музеев и залов (BuildPlaceTitleBaseWithCategory): «Гостиницы рядом с Южным
    ''' (автостанцией) — Самара, улица Авроры, 207». Там, где название и есть категория
    ''' («Автовокзал»), она не повторяется.
    ''' </summary>
    Private Function StationTitle(Optional includeCategory As Boolean = True) As String
        ' Категория из справочника (json_ таблицы busvokzal) — та же, что уже стоит в
        ' сниппете этой страницы. Половина записей так и называется «Автовокзал», и там
        ' категория совпадает с названием — она выбрасывается (сверка по именительному),
        ' иначе вышло бы «Автовокзалом (автовокзалом)». Остаётся она там, где
        ' действительно что-то говорит: «Южный» — автостанция, «Речной» — автовокзал.
        Dim category As String = If(includeCategory, CategoryForSentence(ResolvedStationCategory), "")

        If Not String.IsNullOrEmpty(category) AndAlso Not String.IsNullOrEmpty(ResolvedStationName) AndAlso
           ResolvedStationName.IndexOf(category, StringComparison.OrdinalIgnoreCase) >= 0 Then
            category = ""
        End If

        ' Приёмы те же, что в BuildPlaceTitleBaseWithCategory, и по тем же причинам: есть
        ' творительный у названия — категория идёт за ним в скобках и в том же падеже; нет
        ' — в падеж ставится сама категория, а название остаётся как есть («рядом с
        ' автостанцией Южный»); не склонилось ни то ни другое — прежний вид с двоеточием.
        Dim declined As String = CategoryInInstrumental(category)
        Dim head As String

        If Not String.IsNullOrEmpty(ResolvedStationNameInstr) Then
            head = "Гостиницы рядом с " & H(ResolvedStationNameInstr) &
                   CategoryInBrackets(If(declined.Length > 0, declined, category))
        ElseIf declined.Length > 0 Then
            head = "Гостиницы рядом с " & H(declined) & " " & H(ResolvedStationName)
        Else
            head = "Гостиницы рядом: " & H(ResolvedStationName) & CategoryInBrackets(category)
        End If

        Dim address As String = HotelsFormat.FormatHotelAddress(ResolvedPlaceAddress, ResolvedCountryName)

        If Not String.IsNullOrEmpty(address) Then
            ' Район области (AreaSuffix) сюда не добавляем: адрес и так начинается с
            ' города, и "…, Пушкинский район — Казань, улица Девятаева, 15" было бы
            ' длинно и дважды об одном.
            Return head & " — " & H(address)
        End If

        Return head & AreaSuffix() & CityInPrepositional(True)
    End Function

    ''' <summary>
    ''' База title объектного лендинга БЕЗ названия категории объекта: только имя
    ''' (в творительном из справочника, если есть) + город + район. H1 по-прежнему
    ''' собирается прежними BuildPlaceTitleBaseWithCategory/StationTitle и категорию
    ''' сохраняет — из title её убрали только по просьбе владельца.
    ''' Без падежа названия — тот же запасной вид с двоеточием, что у BuildPlaceTitleBase.
    ''' </summary>
    Private Function BuildPlaceTitleNoCategory(placeName As String, placeNameInstrumental As String) As String
        Dim namePart As String
        If Not String.IsNullOrEmpty(placeNameInstrumental) Then
            namePart = H(placeNameInstrumental.Trim())
        ElseIf Not String.IsNullOrEmpty(placeName) Then
            ' Падежной формы нет — единый шаблон не переходим на «рядом: …», а
            ' ставим имя в кавычки в именительном падеже: «рядом с «Охотный ряд»».
            ' Так у ВСЕХ объектных лендингов один зачин «Отели рядом с … в городе».
            namePart = QuotedPlaceName(placeName.Trim(), True)
        Else
            Return ""
        End If

        Return "Гостиницы рядом с " & namePart & CityInPrepositional(True) & AreaSuffix()
    End Function

    Private Function BuildPlaceTitleBase(placeName As String, placeNameInstrumental As String) As String
        If Not String.IsNullOrEmpty(placeNameInstrumental) Then
            Return "Гостиницы рядом с " & H(placeNameInstrumental) & AreaSuffix()
        End If

        Return "Гостиницы рядом: " & H(placeName) & AreaSuffix()
    End Function

    ''' <summary>
    ''' Заголовок лендинга места — то же, что BuildPlaceTitleBase, плюс категория
    ''' объекта из справочника: "Гостиницы рядом с Крокус Сити Холлом (концертным залом)".
    '''
    ''' По просьбе владельца так собираются заголовки концертных залов, зоопарков, музеев,
    ''' научных центров, учебных заведений, пляжей, церквей, ресторанов и торговых центров.
    ''' Остальные типы мест по-прежнему идут через BuildPlaceTitleBase, без категории.
    '''
    ''' Зачем категория. Название само по себе часто ничего не говорит — "Юпитер",
    ''' "Октябрьский", "Аврора" с одинаковым успехом могут оказаться кинотеатром, клубом
    ''' или гостиницей, и по такому заголовку человек в выдаче не понимает, о чём страница.
    ''' Там, где в одной таблице лежат разные по сути места (музеи, научные центры,
    ''' учебные заведения), категория и вовсе единственное, что их различает.
    '''
    ''' Категория берётся из того же Resolved*Category, который уже стоит в сниппете
    ''' страницы (BuildPlaceSnippetLine) — новых данных заголовку не нужно.
    '''
    ''' Приёмы те же, что в BuildPlaceSnippetLine, и по тем же причинам:
    '''   * категория идёт в СКОБКАХ после названия. Падеж названия уже взят готовым из
    '''     справочника (name_tvor), а категорию склонять нечем — в скобках она законно
    '''     остаётся в именительном, в какой бы форме её ни записал справочник;
    '''   * первая буква опускается (CategoryForSentence): в json_ категория записана с
    '''     заглавной, а в середине заголовка это читается как ошибка. Аббревиатуры
    '''     ("ДК", "НИИ") остаются как есть;
    '''   * категория, которая уже стоит в самом названии, выбрасывается — иначе выходит
    '''     "Концертный зал Юпитер (концертный зал)". Сверка по именительному падежу: в
    '''     творительном у названия другое окончание, а именительное есть всегда.
    '''
    ''' Пусто в json_ или колонки нет вовсе (HasTableColumn в соответствующем
    ''' GetXxxCoordinatesWithCity) — заголовок получается ровно такой, каким его давал
    ''' BuildPlaceTitleBase, без скобок.
    '''
    ''' Город в конце — по просьбе владельца: «Гостиницы рядом с баром Happy End в Москве».
    ''' Тем же CityInPrepositional и в том же порядке (город, потом район), что и у соседнего
    ''' BuildPlaceTitleWithCategory, — чтобы два сборщика заголовка не расходились. Без города
    ''' заголовки одноимённых заведений в разных городах совпадали слово в слово, а
    ''' одинаковый title поисковик считает признаком дублей и берёт в выдачу одну страницу
    ''' из всей группы (о том же оговорка у StationTitle). Город не заполнен —
    ''' CityInPrepositional возвращает пустую строку, и заголовок остаётся прежним.
    '''
    ''' Идёт и в title, и в h1: GetPageH1 возвращает GetPageTitle всем, кроме вокзала и
    ''' городского лендинга.
    ''' </summary>
    Private Function BuildPlaceTitleBaseWithCategory(placeName As String, placeNameInstrumental As String,
                                                     placeCategory As String) As String
        Dim category As String = CategoryForSentence(placeCategory)

        If Not String.IsNullOrEmpty(category) AndAlso Not String.IsNullOrEmpty(placeName) AndAlso
           placeName.IndexOf(category, StringComparison.OrdinalIgnoreCase) >= 0 Then
            category = ""
        End If

        If Not String.IsNullOrEmpty(placeNameInstrumental) Then
            ' Название уже в творительном (name_tvor) — ставим в него же и категорию:
            ' "рядом с Крокус Сити Холлом (концертным залом)". Просклонять не удалось —
            ' остаётся именительный, он в скобках тоже читается законно.
            Dim declined As String = CategoryInInstrumental(category)

            If declined.Length > 0 Then
                category = declined
            End If

            Return "Гостиницы рядом с " & H(placeNameInstrumental) &
                   CategoryInBrackets(category) & CityInPrepositional(True) & AreaSuffix()
        End If

        ' Падежной формы у названия нет — так бывает у латиницы, цифр и вообще всего
        ' несклоняемого ("Arbat 21", "Erarta"). Тогда в творительный ставим КАТЕГОРИЮ, а
        ' название оставляем как есть: "Гостиницы рядом с концертным залом Arbat 21".
        ' По-русски это законно (название при родовом слове не склоняется) и читается живой
        ' фразой — в отличие от "Гостиницы рядом: Arbat 21 (концертный зал)", где название
        ' висит после двоеточия, а категория в скобках за ним.
        If category.Length > 0 Then
            Dim categoryLead As String = CategoryInInstrumental(category)

            If categoryLead.Length > 0 Then
                Return "Гостиницы рядом с " & H(categoryLead) & " " &
                       H(placeName) & CityInPrepositional(True) & AreaSuffix()
            End If
        End If

        ' Ни падежа у названия, ни категории (или её не удалось просклонять) — остаётся
        ' прежний вид с двоеточием, подставлять больше нечего.
        Return "Гостиницы рядом: " & H(placeName) &
               CategoryInBrackets(category) & CityInPrepositional(True) & AreaSuffix()
    End Function

    ''' <summary>Категория в скобках для заголовка — или пустая строка, если её нет.</summary>
    Private Function CategoryInBrackets(category As String) As String
        If String.IsNullOrEmpty(category) Then
            Return ""
        End If

        Return " (" & H(category) & ")"
    End Function

    ''' <summary>
    ''' Категория объекта в творительном падеже: "концертный зал" — "концертным залом",
    ''' "дом культуры" — "домом культуры", "филармония" — "филармонией". Пустая строка,
    ''' если просклонять не получилось — тогда вызывающий оставляет именительный.
    '''
    ''' Готовой формы в справочнике нет: name_tvor есть у НАЗВАНИЯ объекта, а категория
    ''' лежит в json_ только в именительном (см. PlaceCategoriesJsonSql). Поэтому здесь
    ''' склонение по окончаниям, а не словарь форм, — и отсюда же главное правило: не
    ''' уверены, что слово попадает под правило, НЕ склоняем вовсе. Именительный в скобках
    ''' читается законно (скобки — вставка), а выдуманная форма — нет.
    '''
    ''' Как разбирается словосочетание. Склоняются прилагательные перед главным словом и
    ''' само главное слово — первое существительное. Всё, что идёт после него, уже стоит в
    ''' родительном падеже ("дом КУЛЬТУРЫ", "дворец СПОРТА") и в творительном не меняется.
    '''
    ''' Аббревиатура в любом слове ("ДК", "КЗ Юпитер") отменяет склонение целиком: по
    ''' окончанию её не просклонять, а "ДКом" — явная ошибка.
    ''' </summary>
    Private Function CategoryInInstrumental(category As String) As String
        If String.IsNullOrEmpty(category) Then
            Return ""
        End If

        Dim words() As String = category.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)

        If words.Length = 0 Then
            Return ""
        End If

        Dim parts As New List(Of String)()
        Dim nounTaken As Boolean = False

        For Each word As String In words
            If nounTaken Then
                parts.Add(word)
                Continue For
            End If

            If LooksLikeAbbreviation(word) Then
                Return ""
            End If

            Dim asAdjective As String = AdjectiveInInstrumental(word)

            If asAdjective.Length > 0 Then
                parts.Add(asAdjective)
                Continue For
            End If

            Dim asNoun As String = NounInInstrumental(word)

            If asNoun.Length = 0 Then
                Return ""
            End If

            parts.Add(asNoun)
            nounTaken = True
        Next

        If Not nounTaken Then
            Return ""
        End If

        Return String.Join(" ", parts)
    End Function

    ''' <summary>
    ''' Сокращение ли это ("ДК", "КЗ", "ДКЗ"). Признак: букв две или больше и заглавных
    ''' среди них тоже две или больше. Обычная категория к этому моменту уже со строчной
    ''' первой буквы (CategoryForSentence), так что под признак попадают только сокращения.
    ''' </summary>
    Private Function LooksLikeAbbreviation(word As String) As Boolean
        Dim letters As Integer = 0
        Dim uppers As Integer = 0

        For Each symbol As Char In word
            If Char.IsLetter(symbol) Then
                letters += 1

                If Char.IsUpper(symbol) Then
                    uppers += 1
                End If
            End If
        Next

        Return letters >= 2 AndAlso uppers >= 2
    End Function

    ''' <summary>
    ''' Прилагательное из именительного в творительный: "концертный" — "концертным",
    ''' "концертная" — "концертной", "летняя" — "летней". Пусто — слово не похоже на
    ''' прилагательное, пусть его разбирает NounInInstrumental.
    '''
    ''' У окончания "-ой" форма зависит от основы: после к, г, х и шипящих выходит "-им"
    ''' ("большой" — "большим", "городской" — "городским"), в остальных случаях "-ым"
    ''' ("молодой" — "молодым").
    ''' </summary>
    Private Function AdjectiveInInstrumental(word As String) As String
        Dim low As String = word.ToLowerInvariant()
        Dim stem As String = If(word.Length >= 2, word.Substring(0, word.Length - 2), "")

        If low.EndsWith("ый") Then
            Return stem & "ым"
        End If

        If low.EndsWith("ий") Then
            Return stem & "им"
        End If

        If low.EndsWith("ой") Then
            Dim beforeEnding As Char = If(low.Length >= 3, low(low.Length - 3), " "c)

            If "кгхжшчщ".IndexOf(beforeEnding) >= 0 Then
                Return stem & "им"
            End If

            Return stem & "ым"
        End If

        If low.EndsWith("ая") Then
            Return stem & "ой"
        End If

        If low.EndsWith("яя") Then
            Return stem & "ей"
        End If

        If low.EndsWith("ое") Then
            Return stem & "ым"
        End If

        If low.EndsWith("ее") Then
            Return stem & "им"
        End If

        Return ""
    End Function

    ''' <summary>
    ''' Заимствованные существительные, которые не склоняются вовсе. Нужны потому, что
    ''' по окончанию их не узнать: "кафе" и "здание" кончаются одинаково, а формы разные.
    ''' Список, а не правило — выдумывать правило здесь не на чем.
    ''' </summary>
    Private Shared ReadOnly IndeclinableNouns As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "кафе", "шоссе", "ателье", "купе", "фойе", "варьете", "желе", "пюре", "турне",
        "резюме", "каре", "бистро", "метро", "кино", "депо", "казино", "лото", "такси"
    }

    ''' <summary>
    ''' Существительное из именительного в творительный: "зал" — "залом", "дворец" —
    ''' "дворцом", "площадка" — "площадкой", "роща" — "рощей", "филармония" —
    ''' "филармонией", "музей" — "музеем", "здание" — "зданием".
    '''
    ''' Пусто там, где по окончанию формы не угадать, и это не недоделка, а намеренный
    ''' отказ:
    '''   * мягкий знак на конце — род по нему не определить, а формы разные
    '''     ("ансамблем", но "площадью");
    '''   * "о", "у", "и", "ы", "э", "ю", "ё" — так кончаются несклоняемые слова ("кино",
    '''     "депо"), и "кином" было бы ошибкой.
    ''' В этих случаях категория останется в именительном.
    ''' </summary>
    Private Function NounInInstrumental(word As String) As String
        Dim low As String = word.ToLowerInvariant()

        ' Несклоняемые на "-е" — список, а не правило: по окончанию их не отличить от
        ' склоняемых ("кафе" не меняется, а "здание" — "зданием", "поле" — "полем").
        ' Без этого выходило "рядом с кафем", а "Кафе" у ресторанных лендингов —
        ' самая частая категория из всех.
        If IndeclinableNouns.Contains(low) Then
            Return ""
        End If

        ' Беглая гласная: "дворец" — "дворцом", а не "дворецом".
        If low.EndsWith("ец") Then
            Return word.Substring(0, word.Length - 2) & "цом"
        End If

        If low.EndsWith("я") Then
            Return word.Substring(0, word.Length - 1) & "ей"
        End If

        If low.EndsWith("а") Then
            Dim beforeEnding As Char = If(low.Length >= 2, low(low.Length - 2), " "c)

            If "жшчщц".IndexOf(beforeEnding) >= 0 Then
                Return word.Substring(0, word.Length - 1) & "ей"
            End If

            Return word.Substring(0, word.Length - 1) & "ой"
        End If

        If low.EndsWith("й") OrElse low.EndsWith("е") Then
            Return word.Substring(0, word.Length - 1) & "ем"
        End If

        Dim last As Char = low(low.Length - 1)

        If "ьоуиыэюё".IndexOf(last) >= 0 Then
            Return ""
        End If

        If "жшчщц".IndexOf(last) >= 0 Then
            Return word & "ем"
        End If

        If "бвгдзклмнпрстфх".IndexOf(last) >= 0 Then
            Return word & "ом"
        End If

        Return ""
    End Function

    ''' <summary>
    ''' Тип места в родительном падеже для сниппета ("Для посещения бара…") — три источника
    ''' по очереди:
    '''   1) таблица готовых форм (CategoryGenitiveForms) — там лежат типы, выбранные
    '''      владельцем, и предлог с падежом в них выверены вручную;
    '''   2) склонение по окончаниям (CategoryInGenitive) — для всего остального, чего в
    '''      таблице нет: "Бар, паб" — "бара", "Кофейня" — "кофейни", "Столовая" —
    '''      "столовой";
    '''   3) fallback — слово самого раздела ("ресторана"), если не вышло ни то, ни другое.
    '''
    ''' Зачем. В таблице restaurant вперемешку лежат рестораны, бары, кафе, столовые и
    ''' пиццерии, а в сниппете у всех стояло одно слово раздела: на странице бара было
    ''' написано "Для посещения ресторана". Владелец это и заметил.
    '''
    ''' Тот же приём, что у аквапарков (см. ветку hasAquaParkId), только там хватило одной
    ''' таблицы форм: типов в json_ у аквапарков конечное число и они известны, а у
    ''' заведений общепита их заметно больше.
    ''' </summary>
    Private Function PlaceKindGenitive(category As String, fallback As String) As String
        Dim fromTable As String = CategoryGenitive(category)

        If fromTable.Length > 0 Then
            Return fromTable
        End If

        Dim declined As String = CategoryInGenitive(CategoryForSentence(category))

        If declined.Length > 0 Then
            Return declined
        End If

        Return fallback
    End Function

    ''' <summary>
    ''' Категория в родительном падеже: "бар" — "бара", "кофейня" — "кофейни", "быстрое
    ''' питание" — "быстрого питания". Пустая строка, если просклонять не получилось —
    ''' тогда вызывающий берёт слово раздела.
    '''
    ''' Разбор словосочетания и отказы — один в один как в CategoryInInstrumental (и по тем
    ''' же причинам, там они расписаны): склоняются прилагательные перед главным словом и
    ''' само главное слово, всё после него уже стоит в родительном и не меняется;
    ''' аббревиатура в любом слове отменяет склонение целиком; не уверены — НЕ склоняем.
    '''
    ''' Одно отличие от творительного: слово-прилагательное БЕЗ существительного здесь
    ''' принимается. "Столовая", "Шашлычная", "Кондитерская" — это существительные,
    ''' перешедшие из прилагательных, и склоняются они по-прилагательному: "для посещения
    ''' столовой". В творительном такой случай отбрасывался, потому что там эта форма идёт
    ''' в заголовок страницы, а здесь — в середину предложения сниппета.
    ''' </summary>
    Private Function CategoryInGenitive(category As String) As String
        If String.IsNullOrEmpty(category) Then
            Return ""
        End If

        Dim words() As String = category.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)

        If words.Length = 0 Then
            Return ""
        End If

        Dim parts As New List(Of String)()
        Dim nounTaken As Boolean = False

        For Each word As String In words
            If nounTaken Then
                parts.Add(word)
                Continue For
            End If

            If LooksLikeAbbreviation(word) Then
                Return ""
            End If

            Dim asAdjective As String = AdjectiveInGenitive(word)

            If asAdjective.Length > 0 Then
                parts.Add(asAdjective)
                Continue For
            End If

            Dim asNoun As String = NounInGenitive(word)

            If asNoun.Length = 0 Then
                Return ""
            End If

            parts.Add(asNoun)
            nounTaken = True
        Next

        Return String.Join(" ", parts)
    End Function

    ''' <summary>
    ''' Прилагательное из именительного в родительный: "быстрое" — "быстрого", "столовая" —
    ''' "столовой", "летняя" — "летней". Пусто — слово не похоже на прилагательное, пусть
    ''' его разбирает NounInGenitive.
    '''
    ''' У окончания "-ий" форма зависит от основы, и это единственное место, где родительный
    ''' сложнее творительного: после к, г, х выходит "-ого" ("русский" — "русского"), в
    ''' остальных случаях "-его" ("синий" — "синего", "хороший" — "хорошего").
    ''' </summary>
    Private Function AdjectiveInGenitive(word As String) As String
        Dim low As String = word.ToLowerInvariant()
        Dim stem As String = If(word.Length >= 2, word.Substring(0, word.Length - 2), "")

        If low.EndsWith("ый") OrElse low.EndsWith("ой") Then
            Return stem & "ого"
        End If

        If low.EndsWith("ий") Then
            Dim beforeEnding As Char = If(low.Length >= 3, low(low.Length - 3), " "c)

            If "кгх".IndexOf(beforeEnding) >= 0 Then
                Return stem & "ого"
            End If

            Return stem & "его"
        End If

        If low.EndsWith("ая") Then
            Return stem & "ой"
        End If

        If low.EndsWith("яя") Then
            Return stem & "ей"
        End If

        If low.EndsWith("ое") Then
            Return stem & "ого"
        End If

        If low.EndsWith("ее") Then
            Return stem & "его"
        End If

        Return ""
    End Function

    ''' <summary>
    ''' Существительное из именительного в родительный: "бар" — "бара", "дворец" —
    ''' "дворца", "кофейня" — "кофейни", "чайхана" — "чайханы", "музей" — "музея",
    ''' "питание" — "питания".
    '''
    ''' Отказы те же, что у NounInInstrumental, и по тем же причинам: мягкий знак на конце
    ''' (род по нему не определить: "ансамбля", но "площади") и "о", "у", "и", "ы", "э",
    ''' "ю", "ё" — так кончаются несклоняемые слова, и угадывать там нечего.
    '''
    ''' А вот известное несклоняемое (IndeclinableNouns) возвращается КАК ЕСТЬ, а не
    ''' отказом: "для посещения бистро", "для посещения кафе" — это и есть его родительный
    ''' падеж. Отказ отправил бы вызывающего к слову раздела, и на странице бистро вышло бы
    ''' "для посещения ресторана" — ровно то, из-за чего правка и делается.
    ''' </summary>
    Private Function NounInGenitive(word As String) As String
        Dim low As String = word.ToLowerInvariant()

        If IndeclinableNouns.Contains(low) Then
            Return word
        End If

        ' Беглая гласная: "дворец" — "дворца", а не "двореца".
        If low.EndsWith("ец") Then
            Return word.Substring(0, word.Length - 2) & "ца"
        End If

        If low.EndsWith("я") OrElse low.EndsWith("й") Then
            ' "кофейня" — "кофейни", "пиццерия" — "пиццерии"; "музей" — "музея".
            Return word.Substring(0, word.Length - 1) & If(low.EndsWith("я"), "и", "я")
        End If

        If low.EndsWith("а") Then
            Dim beforeEnding As Char = If(low.Length >= 2, low(low.Length - 2), " "c)

            If "кгхжшчщ".IndexOf(beforeEnding) >= 0 Then
                Return word.Substring(0, word.Length - 1) & "и"
            End If

            Return word.Substring(0, word.Length - 1) & "ы"
        End If

        If low.EndsWith("е") Then
            Return word.Substring(0, word.Length - 1) & "я"
        End If

        Dim last As Char = low(low.Length - 1)

        If "ьоуиыэюё".IndexOf(last) >= 0 Then
            Return ""
        End If

        If "бвгдзклмнпрстфхжшчщц".IndexOf(last) >= 0 Then
            Return word & "а"
        End If

        Return ""
    End Function

    ''' <summary>
    ''' Разделители внутри одной записи категории. В json_ категория часто записана парой
    ''' синонимов через запятую — "Бар, паб", "Кафе, кофейня", "Гостиница, отель", — и
    ''' встречается косая черта. Это НЕ список разных категорий: разные категории лежат
    ''' отдельными элементами массива, а в заголовок идёт только первый из них
    ''' (JSON_VALUE ... '$[0].name', см. GetRestaurantCoordinatesWithCity и соседние).
    ''' </summary>
    Private Shared ReadOnly CategorySeparators() As Char = {","c, ";"c, "/"c, "|"c}

    ''' <summary>
    ''' Первое слово-категория из записи справочника: "Бар, паб" — "Бар", "Кафе, кофейня"
    ''' — "Кафе".
    '''
    ''' Зачем. Пара синонимов не годится ни в скобки, ни в падеж: "Гостиницы рядом: 13
    ''' Градусов (бар, паб)" — так владелец и увидел страницу. Просклонять такую запись
    ''' нечем (CategoryInInstrumental разбирает её по словам и на "бар," спотыкается),
    ''' поэтому заголовок оставался в именительном и сваливался в запасной вид с
    ''' двоеточием. С одним словом склонение проходит: "Гостиницы рядом с баром 13
    ''' Градусов".
    '''
    ''' Берётся именно ПЕРВОЕ: в справочнике оно и есть основное, остальные — уточнения.
    ''' </summary>
    Private Shared Function FirstCategoryOnly(category As String) As String
        If String.IsNullOrEmpty(category) Then
            Return ""
        End If

        Dim cut As Integer = category.IndexOfAny(CategorySeparators)
        Dim first As String = If(cut >= 0, category.Substring(0, cut), category)

        Return first.Trim()
    End Function

    ''' <summary>
    ''' Категория объекта для середины предложения: в json_ она записана с большой буквы
    ''' ("Музей", "Научно-исследовательский институт"), а в сниппете стоит не в начале, и
    ''' заглавная там выглядит как ошибка.
    '''
    ''' Аббревиатуру ("НИИ", "ЗАГС", "РАН") трогать нельзя, поэтому признак простой: если
    ''' второй символ — тоже заглавная буква, слово оставляем как есть. Для обычных названий
    ''' категорий второй символ строчный, и первая буква опускается.
    ''' </summary>
    Private Function CategoryForSentence(category As String) As String
        If String.IsNullOrEmpty(category) Then
            Return ""
        End If

        Dim clean As String = FirstCategoryOnly(category)
        If clean.Length = 0 Then
            Return ""
        End If

        If clean.Length >= 2 AndAlso Char.IsUpper(clean(1)) Then
            Return clean
        End If

        Return Char.ToLower(clean(0)) & clean.Substring(1)
    End Function

    ''' <summary>
    ''' Резервный сниппет под h1 для лендинга района. Основной блок собирает
    ''' LandingSeoParagraphs. Отдельно от BuildPlaceSnippetLine: там предложение
    ''' строится как "рядом с {чем-то}", а район — не точка на карте, рядом с которой ищут
    ''' жильё, а область, внутри которой его ищут. Ни адреса, ни категории у района тоже нет
    ''' (см. GetDistrictCoordinatesWithCity), так что подставлять здесь нечего.
    ''' </summary>
    Private Function BuildDistrictSnippetLine() As String
        If String.IsNullOrEmpty(ResolvedDistrictName) Then
            Return ""
        End If

        Dim cityPart As String = ""
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            cityPart = ", город " & ResolvedCityName
        End If

        Return "Гостиницы " & DistrictWhereText(ResolvedDistrictName) & cityPart &
            " — подборка по всему району: цены, отзывы и расстояние до центра у каждой. " &
            "Выберите подходящую и забронируйте онлайн."
    End Function

    ''' <summary>
    ''' extraSentences — текст про сам тип объекта, который встаёт между адресом и призывом
    ''' забронировать. Нужен там, где у типа есть что сказать поверх общей формулировки:
    ''' пока это экспоцентры (см. ExpoSnippetExtraText). Необязательный — у остальных типов
    ''' строка остаётся ровно такой же, какой была.
    ''' </summary>
    Private Function BuildPlaceSnippetLine(placeName As String, placeNameInstrumental As String,
                                           placeCategory As String,
                                           Optional extraSentences As String = "") As String
        If String.IsNullOrEmpty(placeName) AndAlso String.IsNullOrEmpty(placeNameInstrumental) Then
            Return ""
        End If

        ' Порядок у обеих веток один: описание → адрес → текст про тип объекта → призыв.
        ' Призыв забронировать идёт последним — после него объяснять уже нечего.
        Dim extraPart As String = If(String.IsNullOrEmpty(extraSentences), "", " " & extraSentences)

        ' Предложение с адресом объекта встаёт между описанием и призывом забронировать —
        ' и здесь, и в ветке без падежа ниже, чтобы сниппет читался одинаково в обоих случаях.
        Dim tail As String =
            " удобны для поездки: транспорт и инфраструктура под рукой." &
            PlaceAddressSentence() &
            extraPart &
            " Ознакомьтесь с отзывами и забронируйте онлайн."

        Dim category As String = CategoryForSentence(placeCategory)
        ' Категория, которая уже стоит в самом названии, ничего не добавляет и читается как
        ' ошибка: «Автовокзалом Калининград (автовокзал)», «Музей современного искусства —
        ' музей». Сверяем по именительному падежу: в творительном окончание другое
        ' («Музеем» не начинается с «Музей»), а именительное название есть всегда.
        If Not String.IsNullOrEmpty(category) AndAlso Not String.IsNullOrEmpty(placeName) AndAlso
           placeName.IndexOf(category, StringComparison.OrdinalIgnoreCase) >= 0 Then
            category = ""
        End If

        If Not String.IsNullOrEmpty(placeNameInstrumental) Then
            ' Категория в скобках сразу после названия: падеж названия уже взят из name_tvor,
            ' а категория в скобках остаётся в именительном законно, в какой бы форме её ни
            ' записал справочник ("рядом с Институтом океанологии (научно-исследовательский
            ' институт) в городе Москва…").
            Dim categoryPart As String = ""
            If Not String.IsNullOrEmpty(category) Then
                categoryPart = " (" & category & ")"
            End If

            Dim cityPartPred As String = ""
            If Not String.IsNullOrEmpty(ResolvedCityName) Then
                cityPartPred = " в городе " & ResolvedCityName
            End If

            Return "Гостиницы рядом с " & placeNameInstrumental & categoryPart & cityPartPred & tail
        End If

        ' Падежа нет — название стоит подлежащим, и категория становится тем, чем оно является:
        ' "Третьяковская галерея — музей, город Москва. Гостиницы рядом — …".
        Dim cityPart As String = ""
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            cityPart = ", город " & ResolvedCityName
        End If

        Dim categoryApposition As String = ""
        If Not String.IsNullOrEmpty(category) Then
            categoryApposition = " — " & category
        End If

        Return placeName & categoryApposition & cityPart &
            ". Гостиницы рядом — удобный вариант для поездки: транспорт и инфраструктура " &
            "под рукой." & PlaceAddressSentence() & extraPart &
            " Ознакомьтесь с отзывами и забронируйте онлайн."
    End Function

    ''' <summary>
    ''' Предложение с адресом самого объекта: «Для посещения автовокзала, особенно если вы
    ''' иногородний, нужно найти место рядом с адресом: Калининград, Железнодорожная улица, 7,
    ''' чтобы остановиться на несколько дней. Оптимально искать жильё в непосредственной
    ''' близости.»
    '''
    ''' Адрес прогоняется через тот же FormatHotelAddress, что и адреса в карточках: из него
    ''' убираются область, район, округ и страна — в сниппете нужен ориентир, а не почтовая
    ''' строка целиком.
    '''
    ''' Пустая строка, если адреса нет (колонки address у справочника может не быть, см.
    ''' addressColumn в HotelsCommon.vb) или неизвестен тип объекта в родительном падеже.
    ''' Начинается с пробела: подставляется сразу после точки предыдущего предложения.
    ''' Результат экранируется на месте вывода, как и вся строка сниппета.
    ''' </summary>
    Private Function PlaceAddressSentence() As String
        If String.IsNullOrEmpty(ResolvedPlaceAddress) OrElse String.IsNullOrEmpty(ResolvedPlaceKindGenitive) Then
            Return ""
        End If

        Dim address As String = HotelsFormat.FormatHotelAddress(ResolvedPlaceAddress, ResolvedCountryName)
        If String.IsNullOrEmpty(address) Then
            Return ""
        End If

        Return " Для посещения " & ResolvedPlaceKindGenitive & ", особенно если вы иногородний, " &
            "нужно найти место рядом с адресом: " & address & ", чтобы остановиться на несколько " &
            "дней. Оптимально искать жильё в непосредственной близости."
    End Function

    Protected Function GetHeroSnippetLine() As String
        If ResolvedVokId > 0 Then
            Dim vokLine As String = BuildVokSnippetLine()
            If Not String.IsNullOrEmpty(vokLine) Then
                Return vokLine
            End If
        End If

        If ResolvedMetroId > 0 Then
            Dim metroLine As String = BuildMetroSnippetLine()
            If Not String.IsNullOrEmpty(metroLine) Then
                Return metroLine
            End If
        End If

        If ResolvedMuseumId > 0 Then
            Dim museumLine As String = BuildPlaceSnippetLine(
                ResolvedMuseumName, ResolvedMuseumNameInstr, ResolvedMuseumCategory)
            If Not String.IsNullOrEmpty(museumLine) Then
                Return museumLine
            End If
        End If

        If ResolvedHospitalId > 0 Then
            Dim hospitalLine As String = BuildPlaceSnippetLine(
                ResolvedHospitalName, ResolvedHospitalNameInstr, ResolvedHospitalCategory)
            If Not String.IsNullOrEmpty(hospitalLine) Then
                Return hospitalLine
            End If
        End If

        If ResolvedMallId > 0 Then
            Dim mallLine As String = BuildPlaceSnippetLine(
                ResolvedMallName, ResolvedMallNameInstr, ResolvedMallCategory)
            If Not String.IsNullOrEmpty(mallLine) Then
                Return mallLine
            End If
        End If

        If ResolvedHallId > 0 Then
            Dim hallLine As String = BuildPlaceSnippetLine(
                ResolvedHallName, ResolvedHallNameInstr, ResolvedHallCategory)
            If Not String.IsNullOrEmpty(hallLine) Then
                Return hallLine
            End If
        End If

        If ResolvedAgencyId > 0 Then
            Dim agencyLine As String = BuildPlaceSnippetLine(
                ResolvedAgencyName, ResolvedAgencyNameInstr, ResolvedAgencyCategory)
            If Not String.IsNullOrEmpty(agencyLine) Then
                Return agencyLine
            End If
        End If

        If ResolvedEduId > 0 Then
            Dim eduLine As String = BuildPlaceSnippetLine(
                ResolvedEduName, ResolvedEduNameInstr, ResolvedEduCategory)
            If Not String.IsNullOrEmpty(eduLine) Then
                Return eduLine
            End If
        End If

        If ResolvedStationId > 0 Then
            Dim stationLine As String = BuildPlaceSnippetLine(
                ResolvedStationName, ResolvedStationNameInstr, ResolvedStationCategory)
            If Not String.IsNullOrEmpty(stationLine) Then
                Return stationLine
            End If
        End If

        If ResolvedVoenkomatId > 0 Then
            Dim voenkomatLine As String = BuildPlaceSnippetLine(
                ResolvedVoenkomatName, ResolvedVoenkomatNameInstr, ResolvedVoenkomatCategory)
            If Not String.IsNullOrEmpty(voenkomatLine) Then
                Return voenkomatLine
            End If
        End If

        If ResolvedComplexId > 0 Then
            Dim complexLine As String = BuildPlaceSnippetLine(
                ResolvedComplexName, ResolvedComplexNameInstr, ResolvedComplexCategory)
            If Not String.IsNullOrEmpty(complexLine) Then
                Return complexLine
            End If
        End If

        If ResolvedBathhouseId > 0 Then
            Dim bathhouseLine As String = BuildPlaceSnippetLine(
                ResolvedBathhouseName, ResolvedBathhouseNameInstr, ResolvedBathhouseCategory)
            If Not String.IsNullOrEmpty(bathhouseLine) Then
                Return bathhouseLine
            End If
        End If

        If ResolvedCourtId > 0 Then
            Dim courtLine As String = BuildPlaceSnippetLine(
                ResolvedCourtName, ResolvedCourtNameInstr, ResolvedCourtCategory)
            If Not String.IsNullOrEmpty(courtLine) Then
                Return courtLine
            End If
        End If

        If ResolvedRestaurantId > 0 Then
            Dim restaurantLine As String = BuildPlaceSnippetLine(
                ResolvedRestaurantName, ResolvedRestaurantNameInstr, ResolvedRestaurantCategory)
            If Not String.IsNullOrEmpty(restaurantLine) Then
                Return restaurantLine
            End If
        End If

        If ResolvedChurchId > 0 Then
            Dim churchLine As String = BuildPlaceSnippetLine(
                ResolvedChurchName, ResolvedChurchNameInstr, ResolvedChurchCategory)
            If Not String.IsNullOrEmpty(churchLine) Then
                Return churchLine
            End If
        End If

        If ResolvedZagsId > 0 Then
            Dim zagsLine As String = BuildPlaceSnippetLine(
                ResolvedZagsName, ResolvedZagsNameInstr, ResolvedZagsCategory)
            If Not String.IsNullOrEmpty(zagsLine) Then
                Return zagsLine
            End If
        End If

        If ResolvedExpoId > 0 Then
            Dim expoLine As String = BuildPlaceSnippetLine(
                ResolvedExpoName, ResolvedExpoNameInstr, ResolvedExpoCategory, ExpoSnippetExtraText())
            If Not String.IsNullOrEmpty(expoLine) Then
                Return expoLine
            End If
        End If

        If ResolvedStadiumId > 0 Then
            Dim stadiumLine As String = BuildPlaceSnippetLine(
                ResolvedStadiumName, ResolvedStadiumNameInstr, ResolvedStadiumCategory)
            If Not String.IsNullOrEmpty(stadiumLine) Then
                Return stadiumLine
            End If
        End If

        If ResolvedTheaterId > 0 Then
            Dim theaterLine As String = BuildPlaceSnippetLine(
                ResolvedTheaterName, TheaterNameInstrumental(), ResolvedTheaterCategory)
            If Not String.IsNullOrEmpty(theaterLine) Then
                Return theaterLine
            End If
        End If

        If ResolvedNightClubId > 0 Then
            Dim nightClubLine As String = BuildPlaceSnippetLine(
                ResolvedNightClubName, ResolvedNightClubNameInstr, ResolvedNightClubCategory,
                NightClubSnippetExtraText())
            If Not String.IsNullOrEmpty(nightClubLine) Then
                Return nightClubLine
            End If
        End If

        If ResolvedAquaParkId > 0 Then
            ' Сначала вариант с падежом типа — тот же приём, что в заголовке. Типа нет в
            ' таблице падежей — общая ветка, как у музея.
            Dim aquaParkTyped As String = BuildSnippetLineWithCategory(
                ResolvedAquaParkName, ResolvedAquaParkCategory)
            If Not String.IsNullOrEmpty(aquaParkTyped) Then
                Return aquaParkTyped
            End If

            Dim aquaParkLine As String = BuildPlaceSnippetLine(
                ResolvedAquaParkName, ResolvedAquaParkNameInstr, ResolvedAquaParkCategory)
            If Not String.IsNullOrEmpty(aquaParkLine) Then
                Return aquaParkLine
            End If
        End If

        If ResolvedZooId > 0 Then
            Dim zooLine As String = BuildPlaceSnippetLine(
                ResolvedZooName, ResolvedZooNameInstr, ResolvedZooCategory)
            If Not String.IsNullOrEmpty(zooLine) Then
                Return zooLine
            End If
        End If

        If ResolvedFsinId > 0 Then
            Dim fsinLine As String = BuildPlaceSnippetLine(
                ResolvedFsinName, ResolvedFsinNameInstr, ResolvedFsinCategory)
            If Not String.IsNullOrEmpty(fsinLine) Then
                Return fsinLine
            End If
        End If

        If ResolvedFactoryId > 0 Then
            Dim factoryLine As String = BuildPlaceSnippetLine(
                ResolvedFactoryName, ResolvedFactoryNameInstr, ResolvedFactoryCategory)
            If Not String.IsNullOrEmpty(factoryLine) Then
                Return factoryLine
            End If
        End If

        If ResolvedMfcId > 0 Then
            Dim mfcLine As String = BuildPlaceSnippetLine(
                ResolvedMfcName, ResolvedMfcNameInstr, ResolvedMfcCategory)
            If Not String.IsNullOrEmpty(mfcLine) Then
                Return mfcLine
            End If
        End If

        If ResolvedMosqueId > 0 Then
            Dim mosqueLine As String = BuildPlaceSnippetLine(
                ResolvedMosqueName, ResolvedMosqueNameInstr, ResolvedMosqueCategory)
            If Not String.IsNullOrEmpty(mosqueLine) Then
                Return mosqueLine
            End If
        End If

        If ResolvedParkId > 0 Then
            Dim parkLine As String = BuildPlaceSnippetLine(
                ResolvedParkName, ResolvedParkNameInstr, ResolvedParkCategory)
            If Not String.IsNullOrEmpty(parkLine) Then
                Return parkLine
            End If
        End If

        If ResolvedEmbassyId > 0 Then
            Dim embassyLine As String = BuildPlaceSnippetLine(
                ResolvedEmbassyName, ResolvedEmbassyNameInstr, ResolvedEmbassyCategory,
                EmbassySnippetExtraText())
            If Not String.IsNullOrEmpty(embassyLine) Then
                Return embassyLine
            End If
        End If

        If ResolvedBeachId > 0 Then
            Dim beachLine As String = BuildPlaceSnippetLine(
                ResolvedBeachName, ResolvedBeachNameInstr, ResolvedBeachCategory)
            If Not String.IsNullOrEmpty(beachLine) Then
                Return beachLine
            End If
        End If

        If ResolvedDistrictId > 0 Then
            Dim districtLine As String = BuildDistrictSnippetLine()
            If Not String.IsNullOrEmpty(districtLine) Then
                Return districtLine
            End If
        End If

        If ResolvedScienceId > 0 Then
            Dim scienceLine As String = BuildPlaceSnippetLine(
                ResolvedScienceName, ResolvedScienceNameInstr, ResolvedScienceCategory)
            If Not String.IsNullOrEmpty(scienceLine) Then
                Return scienceLine
            End If
        End If

        Dim cityLine As String = BuildCitySnippetLine()
        If Not String.IsNullOrEmpty(cityLine) Then
            Return cityLine
        End If

        Return GetTodayRecommendationLine()
    End Function

    ''' <summary>
    ''' Строка под заголовком на обычном городском лендинге — 2-3 предложения, и каждое из
    ''' данных именно этого города. Раньше здесь у всех городов стояла одна и та же фраза
    ''' "Рекомендации для Вас: наличие свободных мест и цены на сегодня, {дата}" — она не
    ''' говорила о городе ничего.
    '''
    '''   1. "Суздаль — в регионе Владимирская область." / "Владимир — административный центр
    '''      региона Владимирская область." Центр или нет — из parts.obl_center
    '''      (ResolvedPartOblCenterCityId, та же колонка, по которой в title дописывается
    '''      регион, см. CityRegionSuffix). Регион с названием города совпадает (Москва,
    '''      Санкт-Петербург) — предложение пропускается: "Москва — административный центр
    '''      региона Москва" ничего не сообщает.
    '''   2. "В Москве 265 станций метро, 125 районов и 3 пляжа — гостиницу можно искать рядом
    '''      с нужной точкой." Числа настоящие: это те самые списки, которые открываются в
    '''      модалке выбора места (AvailableMetroStations/AvailableDistricts/AvailableBeaches,
    '''      заполняются в Page_Load). У города без метро и районов предложение пропускается.
    '''   3. "Рядом с гостиницами — торговые центры, музеи и зоопарки." Что есть в этом городе
    '''      из блока "Справочник" (CatalogSummaryLabels). Тире обязательно: метки идут в
    '''      именительном падеже.
    '''
    ''' Падеж города берётся готовым из справочника (city_pred, вместе с предлогом — "в
    ''' Москве", как в h1); не заполнен — "В городе Москва", как в строках вокзала и метро.
    '''
    ''' Если своего набралось меньше двух предложений, последним дописывается прежняя строка
    ''' с сегодняшней датой: одно предложение под заголовком смотрится обрывком. Совсем
    ''' ничего не собралось (нет даже названия города) — возвращаем "", и дальше по стеку
    ''' отработает прежняя строка целиком.
    '''
    ''' Результат экранируется на месте вывода (H(GetHeroSnippetLine()) в Landing.aspx),
    ''' поэтому здесь возвращается обычный текст — и метки каталогов берутся неэкранированные
    ''' (CatalogSummaryLabels, а не CatalogSummaryPhrase).
    ''' </summary>
    Private Function BuildCitySnippetLine() As String
        If Not IsPlainCityLanding() OrElse String.IsNullOrEmpty(ResolvedCityName) Then
            Return ""
        End If

        Dim sentences As New List(Of String)()

        If Not String.IsNullOrEmpty(ResolvedPartName) AndAlso
           Not String.Equals(ResolvedPartName, ResolvedCityName, StringComparison.OrdinalIgnoreCase) Then
            If ResolvedPartOblCenterCityId > 0 AndAlso ResolvedPartOblCenterCityId = ResolvedCityId Then
                sentences.Add(ResolvedCityName & " — административный центр региона " & ResolvedPartName & ".")
            Else
                sentences.Add(ResolvedCityName & " — в регионе " & ResolvedPartName & ".")
            End If
        End If

        Dim landmarks As New List(Of String)()
        If AvailableMetroStations IsNot Nothing AndAlso AvailableMetroStations.Count > 0 Then
            landmarks.Add(HotelsFormat.PluralCount(AvailableMetroStations.Count,
                "станция метро", "станции метро", "станций метро"))
        End If
        If AvailableDistricts IsNot Nothing AndAlso AvailableDistricts.Count > 0 Then
            landmarks.Add(HotelsFormat.PluralCount(AvailableDistricts.Count, "район", "района", "районов"))
        End If
        If AvailableBeaches IsNot Nothing AndAlso AvailableBeaches.Count > 0 Then
            landmarks.Add(HotelsFormat.PluralCount(AvailableBeaches.Count, "пляж", "пляжа", "пляжей"))
        End If

        If landmarks.Count > 0 Then
            sentences.Add(CitySnippetPlace() & " " & JoinWithAnd(landmarks) &
                " — гостиницу можно искать рядом с нужной точкой.")
        End If

        Dim catalogs As String = JoinWithAnd(CatalogSummaryLabels(3))
        If Not String.IsNullOrEmpty(catalogs) Then
            sentences.Add("Рядом с гостиницами — " & catalogs & ".")
        End If

        If sentences.Count = 0 Then
            Return ""
        End If

        If sentences.Count < 2 Then
            sentences.Add(WithTrailingPeriod(GetTodayRecommendationLine()))
        End If

        Return String.Join(" ", sentences)
    End Function

    ''' <summary>
    ''' Вся строка сниппета под заголовком — готовой разметкой, для вывода в Landing.aspx.
    '''
    ''' Отдельная функция нужна из-за порядка экранирования. Сам сниппет — обычный текст
    ''' (см. GetHeroSnippetLine), и экранировать его обязательно; приглашение на страницу
    ''' выходных — уже разметка со ссылкой, и второе экранирование показало бы посетителю
    ''' сам тег. В разметке два разных вывода в одном абзаце читались бы как недосмотр,
    ''' поэтому склейка живёт здесь, где рядом с ней стоит это пояснение.
    '''
    ''' WithTrailingPeriod не для красоты: у городского сниппета предложения кончаются
    ''' точкой, а у запасной строки с сегодняшней датой — нет
    ''' (GetTodayRecommendationLine), и без точки вышло бы "…цены на сегодня, 10 ноября
    ''' Собираетесь на выходные в Москве?". Ставим её только когда приглашение есть: без
    ''' него строка остаётся ровно такой, какой была до этой правки.
    ''' </summary>
    Protected Function HeroSnippetHtml() As String
        Dim line As String = GetHeroSnippetLine()
        Dim invite As String = WeekendInviteHtml()

        ' Точку в конце ставим только когда дальше идёт приглашение (см. пояснение выше).
        Dim text As String = If(invite.Length = 0, line, WithTrailingPeriod(line))

        ' Метку соседних станций меняем на разметку ПОСЛЕ экранирования: иначе ссылки
        ' показались бы тегами (см. BuildMetroSnippetLine). Метки в строке нет — Replace
        ' просто ничего не делает, и на всех остальных лендингах поведение прежнее.
        Return H(text).Replace(MetroNeighboursToken, MetroNeighboursHtml()) & invite
    End Function

    ''' <summary>
    ''' Приглашение в гид «Чем заняться в выходные» — последней фразой сниппета, со ссылкой
    ''' на /{city2}/{city_id}/weekend.
    '''
    ''' Отдаёт ГОТОВУЮ РАЗМЕТКУ, а не текст, и этим отличается от остальных кусков сниппета:
    ''' в ней ссылка, а сам сниппет выводится через H() (см. Landing.aspx). Поэтому всё, что
    ''' приходит из данных, экранируется здесь же — и название города, и адрес. Отсюда и
    ''' Html в имени: перепутать два порядка экранирования в этом файле легко, и имя об этом
    ''' предупреждает.
    '''
    ''' Только на обычном городском лендинге (IsPlainCityLanding — то же условие, что у
    ''' городского сниппета): на странице улицы или музея речь о другом месте, и приглашение
    ''' туда было бы не к месту.
    '''
    ''' Город в предложном — тем же city_pred, что и во всём сниппете (он хранится уже с
    ''' предлогом: "в Москве"); не заполнен — "в городе Сочи".
    '''
    ''' Проверять, есть ли у города готовый текст, не нужно: страница выходных работает у
    ''' любого города, а текста в базе может ещё не быть — первый заход его и напишет (см.
    ''' App_Code/WeekendGuide.vb). Лишний запрос к базе ради ссылки того не стоит.
    ''' </summary>
    Protected Function WeekendInviteHtml() As String
        If Not IsPlainCityLanding() Then
            Return ""
        End If

        If ResolvedCityId <= 0 OrElse String.IsNullOrEmpty(ResolvedCityName) Then
            Return ""
        End If

        ' Адрес собирается теми же кусками и той же UrlSlug, что канонический адрес города
        ' выше (см. Response.RedirectPermanent в Page_Load) и CanonicalPath на самой
        ' странице выходных: иначе ссылка вела бы на адрес, отвечающий 301.
        Dim href As String = "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" &
                             ResolvedCityId.ToString(CultureInfo.InvariantCulture) & "/weekend"

        ' Ссылкой — само обещание («уже всё придумали за вас»), а не вся фраза: щёлкают по
        ' обещанию, а не по вопросу. Три дня и перечисление в хвосте — не для красоты: гид
        ' правда пишется на пятницу, субботу и воскресенье и правда про кофе, смотровые и
        ' места с характером (см. задание модели в WeekendGuide.Prompt). Обещать в ссылке
        ' больше, чем лежит на странице, — верный способ получить отказ сразу после клика.
        ' Пока статьи для этого города нет, ссылка идёт с nofollow и noindex: вести по ней
        ' робота не за чем — он увидит заглушку, а текст ему никто не напишет (его просит
        ' скрипт, а робот скриптов не выполняет). Как только статья написана и лежит в базе,
        ' ссылка становится обычной.
        '
        ' Вопрос к базе короткий и с памятью на час (HasStored), а не чтение всей статьи:
        ' это самая посещаемая страница сайта.
        Dim rel As String = ""

        If Not WeekendGuide.HasStored(ResolvedCityId) Then
            rel = " rel=""nofollow noindex"""
        End If

        Return " Выходные" & CityInPrepositional(True) & "? " &
               "<a class=""hero-weekend-link"" href=""" & H(href) & """" & rel & ">Уже всё придумали за вас</a>" &
               " — план на три дня: кофе, смотровые и места с характером."
    End Function

    ''' <summary>
    ''' "В Москве" (city_pred уже с предлогом, как в h1) или "В городе Москва", когда
    ''' предложного падежа в справочнике нет — та же запасная формулировка, что в строках
    ''' вокзала и метро.
    ''' </summary>
    Private Function CitySnippetPlace() As String
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return WithCapitalFirst(ResolvedCityNamePred)
        End If
        Return "В городе " & ResolvedCityName
    End Function

    ''' <summary>
    ''' Дописывает к заголовку уточнение по активно выбранным фильтрам (метро/район/пляж, звёзды,
    ''' тип размещения, цена) — иначе title/h1/meta description (см. GetPageDescription, тоже
    ''' строится из GetPageTitle) не менялись бы при выборе фильтра вообще, хотя показанная
    ''' выдача уже другая. Порядок — от самого конкретного к самому общему: уточнение места,
    ''' затем звёзды/тип/цена. Пустая строка ни по одному фильтру — просто не добавляется.
    ''' </summary>
    Private Function AppendFilterSummary(baseTitle As String) As String
        Dim parts As New List(Of String)()

        ' Метро/район/пляж взаимоисключающие в UI (см. Page_Load) — первое непустое. H() —
        ' названия из БД, тут не через готовую разметку (как в сайдбаре), а прямо в
        ' title/h1/meta, экранируем сами, как и остальные куски baseTitle.
        If Not String.IsNullOrEmpty(SelectedMetroLabel()) Then
            parts.Add("у метро " & H(SelectedMetroLabel()))
        ElseIf Not String.IsNullOrEmpty(SelectedDistrictLabel()) Then
            parts.Add(H(DistrictWhereText(SelectedDistrictLabel())))
        ElseIf Not String.IsNullOrEmpty(SelectedBeachLabel()) Then
            parts.Add("у пляжа " & H(SelectedBeachLabel()))
        End If

        Dim starValues As New List(Of Integer)()
        For Each s As String In ReadSelectedStars()
            Dim n As Integer
            If Integer.TryParse(s, n) AndAlso n >= 1 AndAlso n <= 5 AndAlso Not starValues.Contains(n) Then
                starValues.Add(n)
            End If
        Next
        starValues.Sort()
        If starValues.Count = 1 Then
            parts.Add(starValues(0).ToString() & " " & StarsWord(starValues(0)))
        ElseIf starValues.Count > 1 Then
            parts.Add(String.Join("-", starValues) & " звёзд")
        End If

        Dim typeLabels As New List(Of String)()
        For Each key As String In ReadSelectedTypes()
            Dim label As String = Nothing
            If HotelsDb.AccommTypeLabels.TryGetValue(key, label) AndAlso Not typeLabels.Contains(label) Then
                typeLabels.Add(label)
            End If
        Next
        If typeLabels.Count > 0 Then
            parts.Add(String.Join("/", typeLabels))
        End If

        Dim priceMinValue As Double
        Dim priceMin As Double? = If(HotelsDb.TryParseInvariant(Q("pricemin"), priceMinValue), priceMinValue, CType(Nothing, Double?))
        Dim priceMaxValue As Double
        Dim priceMax As Double? = If(HotelsDb.TryParseInvariant(Q("pricemax"), priceMaxValue), priceMaxValue, CType(Nothing, Double?))
        ' Тот же знак валюты, что и везде на странице: границы цены задаются в ней же.
        Dim priceSign As String = " " & PriceFilterCurrencySymbol()
        If priceMin.HasValue AndAlso priceMax.HasValue Then
            parts.Add("от " & FormatPriceWhole(priceMin.Value) & " до " & FormatPriceWhole(priceMax.Value) & priceSign)
        ElseIf priceMin.HasValue Then
            parts.Add("от " & FormatPriceWhole(priceMin.Value) & priceSign)
        ElseIf priceMax.HasValue Then
            parts.Add("до " & FormatPriceWhole(priceMax.Value) & priceSign)
        End If

        If parts.Count = 0 Then
            Return baseTitle
        End If

        Return baseTitle & ": " & String.Join(", ", parts)
    End Function

    ''' <summary>Согласование "N звезда/звезды/звёзд" — count здесь всегда 1..5 (см.
    ''' AppendFilterSummary), поэтому без общего случая 11-14 (там он не наступает).</summary>
    Private Function StarsWord(count As Integer) As String
        Select Case count Mod 10
            Case 1
                Return "звезда"
            Case 2, 3, 4
                Return "звезды"
            Case Else
                Return "звёзд"
        End Select
    End Function

    Private Function FormatPriceWhole(value As Double) As String
        Return HotelsFormat.MoneyNumber(value)
    End Function

    ''' <summary>
    ''' Заголовок про город — без улицы, вокзала и станции из адреса страницы. Нужен, когда
    ''' на таком лендинге выбран фильтр места: страница становится про "город + метро"
    ''' (см. GetPageTitle).
    '''
    ''' Считает та же процедура, что и обычный городской заголовок
    ''' (usp_GetLandingPageTitle, только без street-полей), с тем же запасным расчётом в
    ''' VB, если она недоступна. Приписку про каталоги города (CatalogSummarySuffix) здесь
    ''' не добавляем: к заголовку и так дописывается сам фильтр (AppendFilterSummary), и
    ''' вместе вышло бы слишком длинно.
    ''' </summary>
    Private Function BuildCityTitleBase() As String
        Dim spTitle As String = HotelsDb.GetLandingPageTitle(
            Nothing, ResolvedCityNamePred, Nothing, ResolvedCityName, PartAreaNameForTitle())
        If Not String.IsNullOrEmpty(spTitle) Then
            Return H(spTitle)
        End If

        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return "Гостиницы " & H(ResolvedCityNamePred) & AreaSuffix()
        End If
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "Гостиницы " & H(ResolvedCityTypePred) & " " & H(ResolvedCityName) & AreaSuffix()
        End If
        Return "Гостиницы"
    End Function

    ''' <summary>
    ''' Название улицы в творительном падеже для «Гостиницы рядом с …» (когда на самой
    ''' улице гостиниц нет). Источник — street_pred («на Абельмановской улице»): снимаем
    ''' предлог и переводим слово-тип и согласованные с ним прилагательные в творительный.
    ''' Для 98% улиц в street_pred последнее слово — «улице», берётся готовое
    ''' предложное окончание и меняется только оно; более редкие типы (переулок, проспект,
    ''' площадь, шоссе…) перечислены явно. Не нашли тип — возвращаем имя как есть.
    ''' </summary>
    Private Function StreetNameForNearTitle() As String
        Dim phrase As String = ResolvedStreetNamePred.Trim()
        If phrase.Length = 0 Then Return H(ResolvedStreetName)

        Dim low As String = phrase.ToLowerInvariant()
        If low.StartsWith("на ") Then
            phrase = phrase.Substring(3)
        ElseIf low.StartsWith("во ") Then
            phrase = phrase.Substring(3)
        ElseIf low.StartsWith("в ") Then
            phrase = phrase.Substring(2)
        End If

        Dim words As String() = phrase.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
        Dim typeIndex As Integer = -1
        Dim masculineType As Boolean = False

        For i As Integer = 0 To words.Length - 1
            Dim w As String = words(i)
            Dim wl As String = w.ToLowerInvariant()
            Dim isType As Boolean = True

            Select Case wl
                Case "улице"
                    words(i) = w.Substring(0, w.Length - 1) & "ей"
                Case "переулке"
                    words(i) = w.Substring(0, w.Length - 1) & "ом" : masculineType = True
                Case "проезде", "проспекте", "бульваре", "тракте", "тупике", "микрорайоне", "квартале"
                    words(i) = w.Substring(0, w.Length - 1) & "ом" : masculineType = True
                Case "шоссе"
                    ' шоссе не склоняется; прилагательное перед ним — склоняем.
                    masculineType = True
                Case "площади"
                    words(i) = w.Substring(0, w.Length - 1) & "ью"
                Case "аллее"
                    words(i) = w.Substring(0, w.Length - 1) & "ей"
                Case "линии"
                    words(i) = w.Substring(0, w.Length - 1) & "ей"
                Case "дороге"
                    words(i) = w.Substring(0, w.Length - 1) & "ой"
                Case "просеке"
                    words(i) = w.Substring(0, w.Length - 1) & "ой"
                Case "набережной"
                    ' Предложное и творительное окончания совпадают.
                Case Else
                    isType = False
            End Select

            If isType Then
                typeIndex = i
                Exit For
            End If
        Next

        If typeIndex < 0 Then Return H(phrase)

        If masculineType Then
            ' «в Береговом переулке» → «Береговым переулком»: прилагательные стоят
            ' непосредственно перед типом; изменяем их окончания -ом/-ем на -ым/-им.
            Dim j As Integer = typeIndex - 1
            While j >= 0
                Dim w As String = words(j)
                Dim wl As String = w.ToLowerInvariant()
                If wl.EndsWith("ом") AndAlso w.Length > 2 Then
                    Dim stem As String = w.Substring(0, w.Length - 2)
                    Dim last As Char = If(stem.Length > 0, Char.ToLowerInvariant(stem(stem.Length - 1)), " "c)
                    ' После к/г/х и шипящих пишется -им (Абрикосовским, Большим), иначе -ым.
                    words(j) = stem & If("кгхжшчщ".IndexOf(last) >= 0, "им", "ым")
                ElseIf wl.EndsWith("ем") AndAlso w.Length > 2 Then
                    words(j) = w.Substring(0, w.Length - 2) & "им"
                Else
                    Exit While
                End If
                j -= 1
            End While
        End If

        Return H(String.Join(" ", words))
    End Function
    ''' <summary>
    ''' База H1/тайтла уличного лендинга без цены. Обычная улица — «Гостиницы/Отели
    ''' {street_pred} {city}», а если на самой улице гостиниц нет — «рядом с …».
    ''' Возвращает готовый HTML (StreetNameForNearTitle и street_pred экранируются).
    ''' </summary>
    Private Function StreetPageHeading(leadWord As String) As String
        If ResolvedStreetId <= 0 OrElse String.IsNullOrEmpty(ResolvedStreetNamePred) Then Return ""
        If StreetMatchedHotels.Count = 0 Then
            Return leadWord & " рядом с " & StreetNameForNearTitle() & CityInPrepositional(True)
        End If
        Return leadWord & " " & H(ResolvedStreetNamePred) & CityInPrepositional(True)
    End Function
    Private Function BuildPageTitleFallback() As String
        If Not String.IsNullOrEmpty(ResolvedStreetNamePred) Then
            Dim title As String
            If ResolvedStreetId > 0 AndAlso StreetMatchedHotels.Count = 0 Then
                title = "Гостиницы рядом с " & StreetNameForNearTitle()
            Else
                title = "Гостиницы " & H(ResolvedStreetNamePred)
            End If
            If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
                title &= " " & H(ResolvedCityNamePred)
            End If
            Return title & AreaSuffix()
        End If
        If Not String.IsNullOrEmpty(ResolvedStreetName) Then
            Return "Гостиницы рядом с " & H(ResolvedStreetName) & AreaSuffix()
        End If
        ' Лендинг на весь город (street_id не указан) — street-полей нет вообще. Короткая
        ' приписка "— рядом ..." из CityCatalogLinks (см. HotelsDb.GetAvailableCatalogsForCity) —
        ' только 2 типа, чтобы не раздувать <title> (см. CatalogSummaryPhrase); полный список —
        ' в GetPageDescription, там лимит по длине мягче.
        ' Ни один из найденных отелей фактически не в этом городе (радиус пришлось раздвинуть
        ' далеко, см. ResolvedAnyHotelInCity/BindResults) — честнее "рядом с", а не "в {городе}".
        If IsPlainCityLanding() AndAlso Not ResolvedAnyHotelInCity AndAlso Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "Гостиницы рядом с " & H(ResolvedCityName) & AreaSuffix() & CatalogSummarySuffix(2)
        End If
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return "Гостиницы " & H(ResolvedCityNamePred) & AreaSuffix() & CatalogSummarySuffix(2)
        End If
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "Гостиницы " & H(ResolvedCityTypePred) & " " & H(ResolvedCityName) & AreaSuffix() & CatalogSummarySuffix(2)
        End If
        Return "Гостиницы рядом с локацией"
    End Function

    ''' <summary>
    ''' Описание страницы для поисковой выдачи.
    '''
    ''' У обычного городского лендинга (без street/vok/metro) оно собирается из 2-3
    ''' предложений, и каждое держится на данных этого города, а не на общей заготовке —
    ''' см. BuildPlainCityDescription, там же порядок предложений и ограничение длины.
    '''
    ''' Зачем так. Раньше у всех городов шёл один и тот же хвост "Информация о наличии мест
    ''' и ценах. Бесплатное бронирование." — ни одного факта про город, и у тысяч страниц
    ''' описание отличалось только названием. Такое описание поисковик либо показывает как
    ''' есть (и оно ничего не обещает), либо отбрасывает и собирает сниппет из текста
    ''' страницы сам. Хвост остался только там, где ни цифр, ни каталогов нет вовсе.
    '''
    ''' У лендингов улицы, вокзала и метро описание своё — из тех же цифр выдачи
    ''' (SearchResultFacts), но без городской формулировки и без списка каталогов: в их
    ''' заголовке уже есть и адрес, и город, а каталоги относятся к городу в целом.
    ''' </summary>
    ''' <summary>
    ''' Description вокзального/аэропортного лендинга. Из заголовка убираем рекламный хвост
    ''' после двоеточия (там уже есть «фото и цены»), а из фактов — счётчик отелей. Иначе
    ''' получается «…: фото и цены: цены от …». Для радиуса уточняем ориентир.
    ''' </summary>
    ''' <summary>
    ''' Description железнодорожного вокзала: без «в радиусе N км» и без ИИ-чата.
    ''' Цена — общий минимум текущей выборки, число вариантов — вся подборка.
    ''' Аэропорты остаются на прежнем BuildVokDescription.
    ''' </summary>
    ''' <summary>
    ''' «рядом с …» текущего объектного лендинга простым текстом для FAQ и description.
    ''' PlaceNearPhrase() уже экранирован; декодируем, потому что на выводе FAQ и
    ''' description экранируют строку целиком. Аэропорт в этот общий список не входит.
    ''' </summary>
    Private Function GenericPlaceNearPlain() As String
        If ResolvedVokId > 0 AndAlso ResolvedVokType = 2 AndAlso Not String.IsNullOrEmpty(ResolvedVokNamePred) Then
            Return "рядом с " & ResolvedVokNamePred.Trim()
        End If
        ' У автовокзалов H1 включает адрес через « — »; в description/FAQ он лишний.
        If ResolvedStationId > 0 Then
            Dim stationPhrase As String = PlaceNearPhrase()
            If Not String.IsNullOrEmpty(stationPhrase) Then Return HttpUtility.HtmlDecode(stationPhrase).Trim()
        End If

        ' У части справочников нет творительного падежа названия. Старый
        ' PlaceNearPhrase() в этом случае отдавал «рядом с Московский зоопарк» —
        ' для FAQ это неграмотно. Берём уже собранную H1-базу: если она с «рядом с»,
        ' переиспользуем её; если с «рядом:», оборачиваем название в «объект „…“».
        ' Город/район из хвоста H1 убираем — description добавит их сам.
        GetPageTitle()
        Dim h1 As String = HttpUtility.HtmlDecode(If(_genericPlaceH1Base, "")).Trim()
        Dim cityTail As String = CityInPrepositional(False).Trim()
        Dim areaTail As String = HttpUtility.HtmlDecode(AreaSuffix())
        Const NearSPrefix As String = "Гостиницы рядом с "
        If h1.StartsWith(NearSPrefix, StringComparison.Ordinal) Then
            Dim phrase As String = h1.Substring("Гостиницы ".Length).Trim()
            If areaTail.Length > 0 AndAlso phrase.EndsWith(areaTail, StringComparison.OrdinalIgnoreCase) Then
                phrase = phrase.Substring(0, phrase.Length - areaTail.Length).TrimEnd()
            End If
            If cityTail.Length > 0 AndAlso phrase.EndsWith(" " & cityTail, StringComparison.OrdinalIgnoreCase) Then
                phrase = phrase.Substring(0, phrase.Length - cityTail.Length - 1).TrimEnd()
            End If
            Return phrase
        End If
        Const NearColonPrefix As String = "Гостиницы рядом: "
        If h1.StartsWith(NearColonPrefix, StringComparison.Ordinal) Then
            Dim tail As String = h1.Substring(NearColonPrefix.Length).Trim()
            If areaTail.Length > 0 AndAlso tail.EndsWith(areaTail, StringComparison.OrdinalIgnoreCase) Then
                tail = tail.Substring(0, tail.Length - areaTail.Length).TrimEnd()
            End If
            If cityTail.Length > 0 AndAlso tail.EndsWith(" " & cityTail, StringComparison.OrdinalIgnoreCase) Then
                tail = tail.Substring(0, tail.Length - cityTail.Length - 1).TrimEnd()
            End If
            If tail.Length > 0 Then Return "рядом с объектом «" & tail & "»"
        End If

        Dim encoded As String = PlaceNearPhrase()
        If String.IsNullOrEmpty(encoded) Then Return ""
        Return HttpUtility.HtmlDecode(encoded).Trim()
    End Function

    ''' <summary>
    ''' Description для всех 27 «прочих» объектных категорий (включая аэропорт) по
    ''' образцу ТЦ: количество вариантов, «рядом с …», город, цена от, средний
    ''' рейтинг, фото/отзывы/бронирование. Без радиуса, ИИ-чата и старых DB-шаблонов.
    ''' </summary>
    Private Function BuildGenericPlaceDescription() As String
        If Not IsGenericPlaceLanding() OrElse ResolvedHotelsFoundCount <= 0 Then Return ""
        Dim nearText As String = GenericPlaceNearPlain()
        If String.IsNullOrEmpty(nearText) Then Return ""
        Dim text As String = HotelsFormat.PluralCount(ResolvedHotelsFoundCount, "вариант размещения", "варианта размещения", "вариантов размещения") &
                             " " & H(nearText) & CityInPrepositional(True) & AreaSuffix()
        If ResolvedMinPriceFound.HasValue Then
            text &= ": цены от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " &
                    PriceFilterCurrencySymbol() & " за ночь"
        End If
        If ResolvedAverageRating.HasValue Then
            text &= ". Средний рейтинг — " &
                    ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " из 5"
        End If
        text &= ". Фото, рейтинг и отзывы. Бронирование онлайн."
        Return text
    End Function
    Private Function BuildVokzalDescription() As String
        If ResolvedVokId <= 0 OrElse ResolvedVokType <> 1 OrElse String.IsNullOrEmpty(ResolvedVokNamePred) OrElse ResolvedHotelsFoundCount <= 0 Then Return ""
        Dim text As String = VokzalPageHeading("Отели") & "."
        If ResolvedMinPriceFound.HasValue Then
            text &= " Минимальная цена в подборке — от " &
                    FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " &
                    PriceFilterCurrencySymbol() & " за ночь."
        End If
        text &= " " &
                HotelsFormat.PluralCount(ResolvedHotelsFoundCount, "вариант размещения", "варианта размещения", "вариантов размещения") &
                ": фото, рейтинг и отзывы, бронирование онлайн."
        Return text
    End Function
    Private Function BuildVokDescription() As String
        If ResolvedVokId <= 0 Then Return ""

        Dim facts As List(Of String) = SearchResultFacts(False)
        If facts.Count = 0 Then Return ""

        Dim baseTitle As String = GetPageTitle()
        Dim colonAt As Integer = baseTitle.IndexOf(":"c)
        If colonAt > 0 Then baseTitle = baseTitle.Substring(0, colonAt).TrimEnd()
        baseTitle = Regex.Replace(baseTitle, "(?:\s|&[^;\s]+;|[^\p{L}\p{N}])*цены\s*$", "", RegexOptions.IgnoreCase).TrimEnd()
        If String.IsNullOrEmpty(baseTitle) Then Return ""

        Dim radiusSuffix As String = ""
        If ResolvedEffectiveRadiusKm > 0 Then
            radiusSuffix = If(ResolvedVokType = 2, " от аэропорта", " от вокзала")
        End If

        Return HotelsFormat.WithChatSentence(baseTitle & ": фото, " & String.Join(", ", facts) & radiusSuffix & ".")
    End Function

    ''' <summary>
    ''' Description лендинга ТРЦ Columbus: без «в радиусе 10 км» (для Москвы это почти
    ''' полгорода, а не пешая доступность). Число отелей и цена — из всей отфильтрованной
    ''' выборки (ResolvedHotelsFoundCount / ResolvedMinPriceFound), метро — ближайшее к ТЦ.
    ''' </summary>
    Private Function BuildColumbusMallDescription() As String
        If Not IsColumbusMallLanding() Then Return ""
        If ResolvedHotelsFoundCount <= 0 OrElse Not ResolvedMinPriceFound.HasValue Then Return ""

        Return "Подборка из " & N(ResolvedHotelsFoundCount) & " отелей и хостелов рядом с ТРЦ Columbus (м. Пражская) в Москве: " &
               "цены от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol() &
               " за ночь, фото, рейтинг и отзывы. Бронирование онлайн."
    End Function

    ''' <summary>
    ''' Description лендинга метро: без «в радиусе N км» и без предложения про чат.
    ''' Минимальная цена — по всей текущей выборке, как в title, FAQ и самой сводке.
    ''' Количество — вся отфильтрованная подборка.
    ''' </summary>
    Private Function BuildMetroDescription() As String
        If ResolvedMetroId <= 0 OrElse String.IsNullOrEmpty(ResolvedMetroName) OrElse ResolvedHotelsFoundCount <= 0 Then Return ""

        Dim text As String = "Отели у метро " & H(MetroPageSubjectPlain()) & CityInPrepositional(True) & "."
        If ResolvedMinPriceFound.HasValue Then
            text &= " Минимальная цена в подборке — от " &
                    FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " &
                    PriceFilterCurrencySymbol() & " за ночь."
        End If
        text &= " " &
                HotelsFormat.PluralCount(ResolvedHotelsFoundCount, "вариант размещения", "варианта размещения", "вариантов размещения") &
                ": фото, рейтинг и отзывы, бронирование онлайн."
        Return text
    End Function
    ''' <summary>
    ''' Description уличного лендинга: без «в радиусе N км» и без фразы про ИИ-чат
    ''' (она дублировалась в og/twitter через тот же GetPageDescription). Цена — общий
    ''' минимум текущей выборки, число вариантов — вся подборка.
    ''' </summary>
    Private Function BuildStreetDescription() As String
        If ResolvedStreetId <= 0 OrElse String.IsNullOrEmpty(ResolvedStreetNamePred) OrElse ResolvedHotelsFoundCount <= 0 Then Return ""

        Dim text As String = StreetPageHeading("Отели") & "."
        If ResolvedMinPriceFound.HasValue Then
            text &= " Минимальная цена в подборке — от " &
                    FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " &
                    PriceFilterCurrencySymbol() & " за ночь."
        End If
        text &= " " &
                HotelsFormat.PluralCount(ResolvedHotelsFoundCount, "вариант размещения", "варианта размещения", "вариантов размещения") &
                ": фото, рейтинг и отзывы, бронирование онлайн."
        Return text
    End Function
    Protected Function GetPageDescription() As String
        Dim driveTimeDescription As String = BuildDriveTimeDescription()
        If driveTimeDescription.Length > 0 Then Return driveTimeDescription

        If IsPlainCityLanding() AndAlso
           (Not String.IsNullOrEmpty(CityPageDescription) OrElse Not String.IsNullOrEmpty(ResolvedCityName)) Then
            Return BuildPlainCityDescription()
        End If

        ' Лендинг точки — метро, вокзал, ЗАГС, церковь и прочие. Описание собирается из тех
        ' же цифр, что стоят в h1 городского лендинга и видны в выдаче ниже по странице.
        '
        ' Зачем вообще: раньше здесь была только запасная ветка — "{заголовок} — актуальные
        ' цены, отзывы и бронирование онлайн на Hotel24". Одна и та же фраза на всех
        ' страницах сайта, без единого факта. Яндекс её либо показывал как есть (видно по
        ' выдаче: "Гостиницы у метро Стахановская — актуальные цены, отзывы и бронирование
        ' онлайн на Hotel24"), либо отбрасывал и собирал сниппет из текста страницы сам.
        ' Описание с цифрами он показывает целиком, и человеку оно говорит больше.
        '
        ' Хвоста "Свободные номера и цены на сегодня, бронирование онлайн." здесь нет
        ' специально. Он занимал 54 знака и не нёс ни одного факта (то же самое верно для
        ' любой страницы сайта), а в выдаче видно примерно 160 знаков описания — после
        ' заголовка с адресом и цифрами выдачи на предложение про чат (WithChatSentence)
        ' места уже не оставалось, и оно уходило за обрез.
        If ResolvedVokId > 0 AndAlso ResolvedVokType = 1 Then
            Dim railwayDescription As String = BuildVokzalDescription()
            If Not String.IsNullOrEmpty(railwayDescription) Then Return railwayDescription
        End If

        If IsGenericPlaceLanding() Then
            Dim genericPlaceDescription As String = BuildGenericPlaceDescription()
            If Not String.IsNullOrEmpty(genericPlaceDescription) Then Return genericPlaceDescription
        End If

        If ResolvedVokId > 0 Then
            Dim vokDescription As String = BuildVokDescription()
            If Not String.IsNullOrEmpty(vokDescription) Then Return vokDescription
        End If

        If ResolvedMallId > 0 Then
            Dim mallDescription As String = BuildColumbusMallDescription()
            If Not String.IsNullOrEmpty(mallDescription) Then Return mallDescription
        End If

        If ResolvedMetroId > 0 Then
            Dim metroDescription As String = BuildMetroDescription()
            If Not String.IsNullOrEmpty(metroDescription) Then Return metroDescription
        End If

        If ResolvedStreetId > 0 Then
            Dim streetDescription As String = BuildStreetDescription()
            If Not String.IsNullOrEmpty(streetDescription) Then Return streetDescription
        End If

        Dim facts As List(Of String) = SearchResultFacts(False)
        If facts.Count > 0 Then
            Return HotelsFormat.WithChatSentence(
                GetPageTitle() & ": " & String.Join(", ", facts) & ".")
        End If

        ' Цифр нет — поиск не отработал или ничего не нашёл. Обещать в описании нечего,
        ' остаётся прежняя общая фраза.
        Return HotelsFormat.PageDescription(GetPageTitle())
    End Function

    ''' <summary>
    ''' Сколько символов отводим описанию городской страницы. Предложение добавляется только
    ''' пока помещается целиком: обрезать описание на полуслове нельзя — в выдаче это
    ''' выглядит как брак, а поисковик всё равно покажет свою усечённую версию.
    ''' </summary>
    Private Const PlainCityDescriptionMaxLength As Integer = 160

    ''' <summary>
    ''' Description городской посадочной — из данных общегородской выборки, без
    ''' редакторского шаблона, эмодзи, радиуса, каталогов и ИИ-чата:
    ''' количество вариантов, минимальная цена с cheapest-объектом, ближайший к
    ''' центру отель как пример верхнего сегмента, средний рейтинг и CTA.
    ''' Общая min-цена выборки (именно её видят title/H1) и min_price_3km для
    ''' FAQ «дешевле в центре» — разные поля и здесь не смешиваются.
    ''' </summary>
    ''' <summary>Родительный падеж типа размещения для фразы «от хостела за 332 ₽».</summary>
    Private Function AccommodationTypeGenitiveLower(typeName As String) As String
        Dim key As String = If(typeName, "").Trim().ToLowerInvariant()
        Select Case key
            Case "отель" : Return "отеля"
            Case "хостел" : Return "хостела"
            Case "гостевой дом" : Return "гостевого дома"
            Case "гостиница" : Return "гостиницы"
            Case "дом отдыха" : Return "дома отдыха"
            Case "другое размещение" : Return "другого размещения"
            Case "коттеджи и дома" : Return "коттеджей и домов"
            Case "глэмпинг" : Return "глэмпинга"
            Case "кемпинг" : Return "кемпинга"
            Case "санаторий" : Return "санатория"
            Case "апартаменты" : Return "апартаментов"
            Case "апарт-отель" : Return "апарт-отеля"
            Case "мини-отель" : Return "мини-отеля"
            Case "мотель" : Return "мотеля"
            Case "замок" : Return "замка"
            Case "ферма" : Return "фермы"
            Case "курорт" : Return "курорта"
            Case "виллы и бунгало" : Return "вилл и бунгало"
            Case Else : Return ""
        End Select
    End Function

    ''' <summary>
    ''' Короткое имя отеля для description: если в названии есть отдельное слово
    ''' Hotel (Four Seasons Hotel Moscow), оставляем часть до него. Остальные имена
    ''' не обрезаем посередине — «Тепло Северной Столицы» не должно стать «Тепло Северной».
    ''' </summary>
    Private Function ShortHotelNameForDescription(name As String) As String
        Dim text As String = If(name, "").Trim()
        If text.Length = 0 Then Return ""
        Dim words As String() = text.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
        For i As Integer = 2 To words.Length - 1
            Dim token As String = words(i).Trim(""""c, "«"c, "»"c, "."c, ","c)
            If String.Equals(token, "Hotel", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(token, "Отель", StringComparison.OrdinalIgnoreCase) Then
                Return String.Join(" ", words.Take(i))
            End If
        Next
        Return text
    End Function

    Private Function BuildPlainCityDescription() As String
        ' 31.12.2026: городская страница общегородская — description из живых данных.
        ' 31.12.2026 (доводка): строка должна целиком влезать в сниппет (~160 знаков):
        ' «N вариантов размещения в Москве и окрестностях: от хостела «…» за 332 ₽
        ' до Four Seasons. Средний рейтинг — 4,6. Бронирование онлайн.»
        ' Без эмодзи, радиуса, каталогов и ИИ-чата.
        If ResolvedHotelsFoundCount <= 0 Then Return HotelsFormat.PageDescription(GetPageTitle())

        Dim lead As String = HotelsFormat.PluralCount(ResolvedHotelsFoundCount, "вариант размещения", "варианта размещения", "вариантов размещения") &
                             CityInPrepositional(True) & " и окрестностях"
        Dim priceRange As String = ""
        Dim topHotel As String = ""
        If ResolvedMinPriceFound.HasValue Then
            priceRange = ": от "
            Dim typeGenitive As String = AccommodationTypeGenitiveLower(ResolvedCheapestHotelType)
            If typeGenitive.Length > 0 Then priceRange &= H(typeGenitive) & " "
            Dim cheapName As String = If(ResolvedCheapestHotelName, "").Trim()
            If cheapName.Length > 0 Then priceRange &= "«" & H(cheapName) & "» "
            priceRange &= "за " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol()
            Dim nearName As String = ShortHotelNameForDescription(ResolvedNearestHotelName)
            If nearName.Length > 0 AndAlso Not String.Equals(ResolvedNearestHotelName, ResolvedCheapestHotelName, StringComparison.OrdinalIgnoreCase) Then
                topHotel = " до " & H(nearName)
            End If
        End If

        Dim ratingText As String = ""
        If ResolvedAverageRating.HasValue Then
            ratingText = " Средний рейтинг — " &
                         ResolvedAverageRating.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & "."
        End If

        Dim text As String = lead & priceRange & topHotel & "." & ratingText & " Бронирование онлайн."
        If text.Length <= PlainCityDescriptionMaxLength Then Return text

        ' Не влезло из-за длинных имён — оставляем тот же смысл без имён.
        Dim shortText As String = lead
        If ResolvedMinPriceFound.HasValue Then
            shortText &= ": от " & FormatPriceWhole(CDbl(ResolvedMinPriceFound.Value)) & " " & PriceFilterCurrencySymbol()
        End If
        shortText &= "." & ratingText & " Бронирование онлайн."
        Return shortText
    End Function

    ''' <summary>
    ''' Точка в конце, если её там нет. Нужна тексту редактора (city.description): он бывает
    ''' и с точкой, и без, а следом идёт ещё предложение.
    ''' </summary>
    Private Function WithTrailingPeriod(value As String) As String
        If String.IsNullOrEmpty(value) Then
            Return value
        End If
        Dim last As Char = value(value.Length - 1)
        If last = "."c OrElse last = "!"c OrElse last = "?"c OrElse last = "…"c Then
            Return value
        End If
        Return value & "."
    End Function

    ''' <summary>
    ''' Первая буква заглавной: факты выдачи собраны для вставки в середину фразы h1
    ''' ("найдено 352 гостиницы"), а здесь с них начинается предложение.
    ''' </summary>
    Private Function WithCapitalFirst(value As String) As String
        If String.IsNullOrEmpty(value) Then
            Return value
        End If
        Return Char.ToUpper(value(0), New CultureInfo("ru-RU")) & value.Substring(1)
    End Function

    ''' <summary>
    ''' " — рядом {summary}" для BuildPageTitleFallback, или "" если CityCatalogLinks пуст —
    ''' см. CatalogSummaryPhrase.
    ''' </summary>
    Private Function CatalogSummarySuffix(maxItems As Integer) As String
        Dim phrase As String = CatalogSummaryPhrase(maxItems)
        If String.IsNullOrEmpty(phrase) Then
            Return ""
        End If
        Return " — рядом " & phrase
    End Function

    ''' <summary>
    ''' Первые maxItems типов из CityCatalogLinks (HotelsDb.GetAvailableCatalogsForCity, тот же
    ''' справочный SQL, что и в блоке "Справочник" внизу страницы) в виде связного перечисления
    ''' "торговые центры, музеи и зоопарки" (CityCatalogLink.SummaryLabel — форма со строчной
    ''' буквы для вставки в текст, не DisplayName из блока-списка). "" — если каталогов нет или
    ''' они ещё не посчитаны (ошибка/street-only лендинг вызвал этот метод раньше срока).
    ''' </summary>
    Private Function CatalogSummaryPhrase(maxItems As Integer) As String
        Dim escaped As New List(Of String)()
        For Each label As String In CatalogSummaryLabels(maxItems)
            escaped.Add(H(label))
        Next
        Return JoinWithAnd(escaped)
    End Function

    ''' <summary>
    ''' Те же метки каталогов, но БЕЗ экранирования — для строки под заголовком
    ''' (BuildCitySnippetLine): она экранируется целиком на месте вывода
    ''' (H(GetHeroSnippetLine()) в Landing.aspx), и готовый H() здесь дал бы двойное
    ''' экранирование — метка с амперсандом превратилась бы в "&amp;amp;".
    ''' В title/description, наоборот, экранируется каждый кусок отдельно до склейки, поэтому
    ''' CatalogSummaryPhrase выше H() применяет.
    ''' </summary>
    Private Function CatalogSummaryLabels(maxItems As Integer) As List(Of String)
        Dim labels As New List(Of String)()
        If CityCatalogLinks Is Nothing OrElse CityCatalogLinks.Count = 0 Then
            Return labels
        End If

        For Each link In CityCatalogLinks
            If labels.Count >= maxItems Then
                Exit For
            End If
            labels.Add(If(link.SummaryLabel, link.DisplayName))
        Next

        Return labels
    End Function

    ''' <summary>
    ''' "торговые центры, музеи и зоопарки" — перечисление с "и" перед последним элементом.
    ''' </summary>
    Private Function JoinWithAnd(items As List(Of String)) As String
        If items Is Nothing OrElse items.Count = 0 Then
            Return ""
        End If
        If items.Count = 1 Then
            Return items(0)
        End If
        Return String.Join(", ", items.Take(items.Count - 1)) & " и " & items(items.Count - 1)
    End Function

    ''' <summary>
    ''' Живой сниппет под h1 — призыв с сегодняшней датой ("Рекомендации для Вас: наличие
    ''' свободных мест и цены на сегодня, среда, 9 сентября"). day/month — из ru-RU (в web.config
    ''' и так culture="ru-RU", но берём культуру явно — на случай другого CurrentCulture потока).
    ''' </summary>
    Protected Function GetTodayRecommendationLine() As String
        Dim todayLine As String = DateTime.Today.ToString("dddd, d MMMM", New CultureInfo("ru-RU"))
        Return "Рекомендации для Вас: наличие свободных мест и цены на сегодня, " & todayLine
    End Function

    ''' <summary>
    ''' Хлебные крошки (schema.org BreadcrumbList). Полная цепочка — Гостиницы → страна →
    ''' регион → город(/улица), кроме Москвы и Санкт-Петербурга: их регион пропускается. Уровни те же, что и на Countries.aspx/Parts.aspx/PartCities.aspx
    ''' (см. HotelsFormat.RenderBreadcrumbs); страна/регион берутся из city.country/city.part
    ''' (см. GetCityCenter/GetStreetCoordinatesWithCity) и пропускаются, если город в БД не
    ''' привязан к стране/региону. Ссылки на город и список улиц — по той же схеме URL, что и
    ''' на основном сайте: /{city2}/{city_id}[/street]. Последний пункт — без ссылки (мы уже на
    ''' этой странице): улица в режиме street_id, иначе сам город.
    ''' </summary>
    Protected Function RenderBreadcrumbs() As String
        If String.IsNullOrEmpty(ResolvedCityUrl) OrElse ResolvedCityId <= 0 Then
            Return ""
        End If

        Dim cityUrl As String = "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId

        Dim items As New List(Of HotelsFormat.BreadcrumbItem)
        items.Add(New HotelsFormat.BreadcrumbItem("Главная", "/"))

        If ResolvedCountryId > 0 Then
            Dim countryPath As String = "/catalog/" & HotelsFormat.UrlSlug(ResolvedCountryUrl) & "/" & ResolvedCountryId
            items.Add(New HotelsFormat.BreadcrumbItem("Гостиницы", "/catalog"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCountryName, countryPath))

            ' 31.12.2026: у городов федерального значения регион дублирует сам город:
            ' «Регион Москва» перед Москвой и «Санкт-Петербургский регион» перед
            ' Санкт-Петербургом в крошках не показываем. Микроразметка BreadcrumbList
            ' строится из того же списка items, поэтому позиции пересчитываются без пропуска.
            Dim partNameTrimmed As String = ResolvedPartName.Trim()
            Dim skipRegionCrumb As Boolean =
                String.Equals(partNameTrimmed, "Регион Москва", StringComparison.OrdinalIgnoreCase) OrElse
                String.Equals(partNameTrimmed, "Санкт-Петербургский регион", StringComparison.OrdinalIgnoreCase)
            If ResolvedPartId > 0 AndAlso Not skipRegionCrumb Then
                Dim partPath As String = countryPath & "/part/" &
                    HttpUtility.UrlPathEncode(HotelsFormat.Slugify(ResolvedPartName)) & "/" & ResolvedPartId
                items.Add(New HotelsFormat.BreadcrumbItem(ResolvedPartName, partPath))
            End If
        End If

        If ResolvedVokId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem(VokCatalogLabel(), cityUrl & "/" & VokUrlSegment()))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedVokName, ""))
        ElseIf ResolvedStreetId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Улицы", cityUrl & "/street"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedStreetName, ""))
        ElseIf ResolvedMetroId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Метро", cityUrl & "/metro"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedMetroName, ""))
        ElseIf ResolvedScienceId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Наука", cityUrl & "/science"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedScienceName, ""))
        ElseIf ResolvedMuseumId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Музеи", cityUrl & "/museums"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedMuseumName, ""))
        ElseIf ResolvedHospitalId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Больницы", cityUrl & "/city-clinical-hospitals"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedHospitalName, ""))
        ElseIf ResolvedMallId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Торговые центры", cityUrl & "/malls"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedMallName, ""))
        ElseIf ResolvedHallId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Концертные залы", cityUrl & "/concert-halls"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedHallName, ""))
        ElseIf ResolvedAgencyId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Госучреждения", cityUrl & "/government-agencies"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedAgencyName, ""))
        ElseIf ResolvedEduId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Учебные заведения", cityUrl & "/edu"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedEduName, ""))
        ElseIf ResolvedStationId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Автовокзалы", cityUrl & "/bus-stations"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedStationName, ""))
        ElseIf ResolvedVoenkomatId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Военкоматы", cityUrl & "/mil"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedVoenkomatName, ""))
        ElseIf ResolvedComplexId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Жилые комплексы", cityUrl & "/residential-complex"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedComplexName, ""))
        ElseIf ResolvedBathhouseId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Бани", cityUrl & "/bathhouses"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedBathhouseName, ""))
        ElseIf ResolvedCourtId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Суды", cityUrl & "/law-court"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCourtName, ""))
        ElseIf ResolvedRestaurantId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Рестораны", cityUrl & "/restaurants"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedRestaurantName, ""))
        ElseIf ResolvedChurchId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Церкви", cityUrl & "/churches"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedChurchName, ""))
        ElseIf ResolvedZagsId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("ЗАГСы", cityUrl & "/zags"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedZagsName, ""))
        ElseIf ResolvedExpoId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "Экспоцентры" — так называется и сам каталог города (ExpoCenters.aspx,
            ' GetBreadcrumbs), подпись должна совпадать с той страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("Экспоцентры", cityUrl & "/expo"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedExpoName, ""))
        ElseIf ResolvedStadiumId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "Стадионы" — так называется и каталог города (Stadiums.aspx), подпись должна
            ' совпадать с той страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("Стадионы", cityUrl & "/stadiums"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedStadiumName, ""))
        ElseIf ResolvedTheaterId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "Театры" — так называется и каталог города (Theaters.aspx), подпись должна
            ' совпадать с той страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("Театры", cityUrl & "/theaters"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedTheaterName, ""))
        ElseIf ResolvedNightClubId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "Ночные клубы" — так называется и каталог города (NightClubs.aspx), подпись
            ' должна совпадать с той страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("Ночные клубы", cityUrl & "/night-clubs"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedNightClubName, ""))
        ElseIf ResolvedEmbassyId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "Посольства" — так называется и каталог города (Embassies.aspx), подпись должна
            ' совпадать с той страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("Посольства", cityUrl & "/embassy"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedEmbassyName, ""))
        ElseIf ResolvedFsinId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "ФСИН" — так называется и каталог города, подпись должна совпадать с той
            ' страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("ФСИН", cityUrl & "/fsin"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedFsinName, ""))
        ElseIf ResolvedFactoryId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "Заводы" — так называется и каталог города, подпись должна совпадать с той
            ' страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("Заводы", cityUrl & "/factories"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedFactoryName, ""))
        ElseIf ResolvedMfcId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "МФЦ" — так называется и каталог города, подпись должна совпадать с той
            ' страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("МФЦ", cityUrl & "/mfc"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedMfcName, ""))
        ElseIf ResolvedMosqueId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "Мечети" — так называется и каталог города, подпись должна совпадать с той
            ' страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("Мечети", cityUrl & "/mosques"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedMosqueName, ""))
        ElseIf ResolvedParkId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' Каталога парков в городе нет (адрес /{city}/{id}/parks правило
            ' RedirectChainBrandedHotelsToCity_ka уводит на сам город), поэтому
            ' промежуточной ссылки в крошках тоже нет.
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedParkName, ""))
        ElseIf ResolvedZooId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "Зоопарки" — так называется и каталог города (Zoo.aspx), подпись должна
            ' совпадать с той страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("Зоопарки", cityUrl & "/zoo"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedZooName, ""))
        ElseIf ResolvedAquaParkId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            ' "Аквапарки" — так называется и каталог города (AquaParks.aspx), подпись должна
            ' совпадать с той страницей, куда ведёт ссылка.
            items.Add(New HotelsFormat.BreadcrumbItem("Аквапарки", cityUrl & "/aqua-parks"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedAquaParkName, ""))
        ElseIf ResolvedVetkaId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Ветки метро", cityUrl & "/vetki"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedVetkaName, ""))
        ElseIf ResolvedBeachId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Пляжи", cityUrl & "/beaches"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedBeachName, ""))
        ElseIf ResolvedDistrictId > 0 Then
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
            items.Add(New HotelsFormat.BreadcrumbItem("Районы", cityUrl & "/area"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedDistrictName, ""))
        Else
            ' Лендинг на весь город — город является последним (некликабельным) пунктом.
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, ""))
        End If

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    ''' <summary>
    ''' Разделы каталога, на которые ставятся ссылки внизу страницы: станции метро, районы,
    ''' пляжи, вокзалы, аэропорты, зоопарки, музеи, научные центры, учебные заведения,
    ''' улицы, церкви и торговые центры — в этом порядке, и только те, у кого у этого города есть хотя бы одна
    ''' запись (проверяет HotelsDb.GetAvailableCatalogsForCity одним общим запросом,
    ''' отдельных обращений к БД тут нет).
    '''
    ''' Не весь CityCatalogLinks, а эти двенадцать: у города их бывает больше двух десятков,
    ''' и списком на всю ширину они были бы не навигацией, а свалкой. Отобраны те, которыми
    ''' посетитель действительно выбирает место: "рядом с метро", "в таком-то районе", "у
    ''' моря", "рядом с вокзалом", "рядом с аэропортом", "рядом с зоопарком", "рядом
    ''' с музеем", "рядом с институтом", "рядом с университетом", "на такой-то улице",
    ''' "рядом с храмом", "рядом с торговым центром".
    '''
    ''' Вокзалы и аэропорты, а следом зоопарки, музеи, наука, учёба, улицы, церкви
    ''' и торговые центры, добавлены
    ''' по просьбе владельца и дописаны в конец, а не в середину: в Москве блок выглядел
    ''' как "Станции метро" и "Районы", и порядок прежних разделов менять незачем.
    '''
    ''' Чего у города нет — того и чипа нет: ключа не будет в CityCatalogLinks, а
    ''' FirstOrDefault ниже вернёт Nothing. Это та же проверка "если есть" для всех
    ''' разделов сразу, отдельного запроса она не стоит.
    '''
    ''' Пустой список — значит ни одного из двенадцати у города нет, и блок не выводится
    ''' вовсе (см. Landing.aspx): заголовок над пустым местом хуже, чем его отсутствие.
    ''' </summary>
    Protected Function CatalogSectionLinks() As List(Of HotelsDb.CityCatalogLink)
        Dim wanted As String() = {"metro", "area", "beaches", "vokzal", "aeroport",
                                  "zoo", "museums", "science", "edu", "street",
                                  "churches", "malls"}
        Dim result As New List(Of HotelsDb.CityCatalogLink)()

        If CityCatalogLinks Is Nothing OrElse CityCatalogLinks.Count = 0 Then
            Return result
        End If

        ' Порядок задаётся wanted, а не порядком в CityCatalogLinks: тот идёт от порядка
        ' ветвей UNION ALL в SQL и для этого блока ничего не значит.
        For Each typeKey As String In wanted
            Dim link As HotelsDb.CityCatalogLink = CityCatalogLinks.FirstOrDefault(
                Function(x) x IsNot Nothing AndAlso String.Equals(x.TypeKey, typeKey, StringComparison.Ordinal))
            If link IsNot Nothing Then
                result.Add(link)
            End If
        Next

        Return result
    End Function

    ''' <summary>
    ''' Значок раздела каталога — готовая разметка SVG, которая встаёт внутрь чипа перед
    ''' подписью (см. CatalogSectionLinks и блок .catalog-sections в Landing.aspx).
    '''
    ''' Почему SVG прямо в разметке, а не шрифт значков. Flaticon на странице уже есть, но
    ''' набор в нём маленький (51 значок, всё про удобства гостиницы): поезда и метро там
    ''' нет вовсе, а подставлять вместо метро автобус — хуже, чем не ставить ничего. К
    ''' тому же шрифт подгружается отложенно (media="print" с onload в шапке), и значки
    ''' из него появлялись бы рывком уже после отрисовки.
    '''
    ''' Все рисунки — контуром в currentColor, то есть цвет берут у самого чипа и сами
    ''' меняются при наведении. Размер задаёт footer.css, здесь его нет намеренно: иначе
    ''' правка размера потребовала бы править разметку.
    '''
    ''' Метро — буква М в круге, как на вывесках: отличить её от поезда с одного взгляда
    ''' проще, чем два похожих вагона.
    '''
    ''' Неизвестный разряд — пустая строка, и чип выводится просто без значка. Так новый
    ''' раздел каталога не обязан ждать, пока ему нарисуют картинку.
    ''' </summary>
    Protected Function CatalogSectionIcon(typeKey As String) As String
        Dim body As String = ""

        Select Case typeKey
            Case "metro"
                body = "<circle cx=""12"" cy=""12"" r=""9""/>" &
                       "<path d=""M8.5 15.5v-7l3.5 4 3.5-4v7""/>"
            Case "area"
                body = "<path d=""m9 4-6 2v14l6-2 6 2 6-2V4l-6 2z""/>" &
                       "<path d=""M9 4v14M15 6v14""/>"
            Case "beaches"
                body = "<path d=""M3.5 12a8.5 8.5 0 0 1 17 0z""/>" &
                       "<path d=""M12 12v6""/>" &
                       "<path d=""M3 20c1.3 0 1.3 1 2.7 1s1.3-1 2.6-1 1.3 1 2.7 1 1.3-1 2.7-1 1.3 1 2.6 1""/>"
            Case "vokzal"
                body = "<rect x=""5"" y=""3"" width=""14"" height=""13"" rx=""3""/>" &
                       "<path d=""M5 10h14""/>" &
                       "<path d=""m7.5 20 1.5-4M16.5 20 15 16""/>"
            Case "aeroport"
                body = "<path d=""M10.5 4.5a1.5 1.5 0 0 1 3 0V9l7.5 5v2l-7.5-2.5V19l2.5 1.8V22L12 21l-4 1v-1.2l2.5-1.8v-5.5L3 16v-2l7.5-5z""/>"
            Case "zoo"
                ' Лапа: четыре пальца и подушечка. Зверя рисовать не стали — в 16 px
                ' (footer.css, .catalog-sections-link svg) слон и любой другой силуэт
                ' превращаются в пятно, а лапа читается и там, и крупно.
                body = "<circle cx=""6.5"" cy=""10"" r=""1.9""/>" &
                       "<circle cx=""10.5"" cy=""6.8"" r=""1.9""/>" &
                       "<circle cx=""14.8"" cy=""7.2"" r=""1.9""/>" &
                       "<circle cx=""18.2"" cy=""10.6"" r=""1.9""/>" &
                       "<path d=""M12.3 12.2c2.6 0 4.7 2 4.7 4.2 0 2-1.7 3.1-3.4 2.6-.9-.3-1.7-.5-2.6 0-1.7.9-3.4-.3-3.4-2.4 0-2.3 2.1-4.4 4.7-4.4z""/>"
            Case "museums"
                ' Портик: двускатная кровля, четыре колонны и стилобат — то, что
                ' читается музеем с одного взгляда и в 16 px (footer.css,
                ' .catalog-sections-link svg), и крупно.
                body = "<path d=""M3.2 9.5 12 4.2l8.8 5.3""/>" &
                       "<path d=""M6 10.5v7.5M10 10.5v7.5M14 10.5v7.5M18 10.5v7.5""/>" &
                       "<path d=""M3.5 20.5h17""/>"
            Case "science"
                ' Колба. Атом с тремя орбитами — более точный знак для науки, но в 16 px
                ' он сливается в пятно (проверено отрисовкой), а колба читается.
                body = "<path d=""M10 3v6.3L4.8 17.8A2 2 0 0 0 6.5 21h11a2 2 0 0 0 1.7-3.2L14 9.3V3""/>" &
                       "<path d=""M9 3h6""/>" &
                       "<path d=""M7.4 14.5h9.2""/>"
            Case "edu"
                ' Студенческая шапочка с кисточкой.
                body = "<path d=""m12 5 9 4-9 4-9-4 9-4z""/>" &
                       "<path d=""M7 11.2V15c0 1.4 2.2 2.5 5 2.5s5-1.1 5-2.5v-3.8""/>" &
                       "<path d=""M21 9v5.5""/>"
            Case "street"
                ' Дорога в перспективе с прерывистой разметкой. Указатель с табличкой
                ' в 16 px читался хуже — тонкие линии сливаются.
                body = "<path d=""M7.5 3 4 21""/>" &
                       "<path d=""m16.5 3 3.5 18""/>" &
                       "<path d=""M12 4.5v2.5M12 10.5v3M12 17v3""/>"
            Case "weekend"
                ' Календарь: рамка, шапка с двумя ушками и отметка на клетке. Три дня
                ' рисовать не стали — в 16 px (footer.css, .catalog-sections-link svg)
                ' клетки сливаются, а календарь с одной отметкой читается.
                body = "<rect x=""3.5"" y=""5"" width=""17"" height=""15.5"" rx=""2.5""/>" &
                       "<path d=""M3.5 10h17""/>" &
                       "<path d=""M8 3v4M16 3v4""/>" &
                       "<path d=""M8.5 14.5h3""/>"
            Case "churches"
                ' Храм: крест, луковичная глава, четверик и вход. Крест над главой —
                ' главное в силуэте: без него значок читался бы просто домиком.
                body = "<path d=""M12 2.2v3.4M10.4 3.6h3.2""/>" &
                       "<path d=""M8.8 11.5c0-2 3.2-3.6 3.2-5.9 0 2.3 3.2 3.9 3.2 5.9""/>" &
                       "<path d=""M7 21v-8.2h10V21""/>" &
                       "<path d=""M4.5 21h15""/>" &
                       "<path d=""M11 21v-4h2v4""/>"
            Case "malls"
                ' Тележка. Сумка и витрина тоже читались, но витрина в 16 px
                ' неотличима от домика, а тележка однозначна.
                body = "<path d=""M3 4h2.2l2.3 11.2a1.6 1.6 0 0 0 1.6 1.3h8.2a1.6 1.6 0 0 0 1.6-1.2L21 8H6""/>" &
                       "<circle cx=""9.5"" cy=""20"" r=""1.3""/>" &
                       "<circle cx=""17.5"" cy=""20"" r=""1.3""/>"
        End Select

        If body.Length = 0 Then
            Return ""
        End If

        Return "<svg viewBox=""0 0 24 24"" fill=""none"" stroke=""currentColor"" stroke-width=""1.6"" " &
               "stroke-linecap=""round"" stroke-linejoin=""round"" aria-hidden=""true"" focusable=""false"">" &
               body & "</svg>"
    End Function

    ''' <summary>
    ''' Показывать ли внизу страницы чипс со ссылкой на гид «Чем заняться в выходные»
    ''' (решение владельца). Только когда гид у города УЖЕ написан и лежит в базе: ссылка
    ''' на заглушку не нужна ни человеку, ни роботу — текст просит скрипт, а робот скриптов
    ''' не выполняет (см. App_Code/WeekendGuide.vb).
    '''
    ''' Этим чипс отличается от приглашения в сниппете (WeekendInviteHtml): там ссылка
    ''' стоит всегда и, пока текста нет, идёт с nofollow — она часть предложения, и убирать
    ''' её на полуслове нельзя. Здесь убрать нечего: нет гида — нет и чипса.
    '''
    ''' В отличие от приглашения, чипс не ограничен городским лендингом: он стоит в одном
    ''' ряду с разделами каталога города, а они выводятся на любой его странице — и на
    ''' улице, и у метро. Гид всё равно про город, и ссылка туда там так же уместна.
    '''
    ''' Запрос к базе короткий и с памятью на час (HasStored), как у приглашения.
    ''' </summary>
    Protected Function ShowWeekendChip() As Boolean
        If ResolvedCityId <= 0 OrElse String.IsNullOrEmpty(ResolvedCityUrl) Then
            Return False
        End If

        Return WeekendGuide.HasStored(ResolvedCityId)
    End Function

    ''' <summary>
    ''' Адрес гида выходных. Собирается теми же кусками, что канонический адрес города и
    ''' ссылка в сниппете, — иначе чипс вёл бы на адрес, отвечающий 301.
    ''' </summary>
    Protected Function WeekendChipUrl() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" &
               ResolvedCityId.ToString(CultureInfo.InvariantCulture) & "/weekend"
    End Function

End Class
