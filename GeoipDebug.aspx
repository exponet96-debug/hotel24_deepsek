<%@ Page Language="VB" AutoEventWireup="true" EnableViewState="false" %><%--

Приёмник короткого адреса /geoip-debug.

Зачем он нужен. Сам ответ собирает Global.asax в Application_BeginRequest — там
лежат GetClientIp, GetCountryFromDb и IsBlockedCountry, и там же проверка идёт ДО
блокировки по странам, иначе страница отладки отвечала бы 403 ровно тем, для кого
она и нужна.

Но до Global.asax запрос должен сначала дойти. На этом сайте короткие адреса
попадают в ASP.NET только через правила web.config: каждый из них (/stat, /about и
прочие) правилом переписывается на свой .aspx. Для /geoip-debug правила не было, и
IIS отвечал 404 сам, не запуская наш код вовсе.

Этот файл и есть цель такого правила (Rewrites_geoip_debug в web.config). В обычной
работе он не отрисовывается никогда: Global.asax перехватывает запрос раньше и
заканчивает его через CompleteRequest. Текст ниже виден только если перехват
сломался — то есть сам является диагностикой.

--%><%
    Response.ContentType = "text/plain; charset=utf-8"
    Response.Write("Перехват в Global.asax не сработал." & vbCrLf)
    Response.Write("Смотрите блок geoip-debug в Application_BeginRequest." & vbCrLf)
%>
