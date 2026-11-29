 <%@ Page Title="Home Page" Language="VB"  Async="true" AutoEventWireup="true" CodeFile="csstest4.aspx.vb" Inherits="csstest4" %>
<!DOCTYPE html >
<html lang="ru" runat="server" id="mypage">
<head runat="server"><title></title>
<meta http-equiv="X-UA-Compatible" content="IE=edge">
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<%-- Страница обслуживает только устаревшие типы мест из правила ref_law_court_st в
     web.config — hotel-for, ski-resorts и kat (других маршрутов сюда нет; fsin, factories,
     mfc, mosques и parks уехали на Landing.aspx). Ни один из них в индексе не нужен. Раньше они
     закрывались строками Disallow в robots.txt, но robots запрещает СКАНИРОВАНИЕ, а не
     индексацию: страницу со ссылками Google берёт в индекс вслепую, без описания, и убрать
     её оттуда нечем — краулер туда не заходит и запрета не видит (в отчёте индексирования
     это строка "Проиндексировано, несмотря на блокировку в robots.txt", 1 218 адресов).
     Теперь наоборот: сканирование разрешено, а тег noindex краулер прочитает и адрес из
     индекса уберёт. follow оставляем — ссылки отсюда на город и каталог обходить можно. --%>
<meta name="robots" content="noindex, follow" />
<meta name="mobile-web-app-capable" content="yes">

<asp:PlaceHolder ID="faq" runat="server"></asp:PlaceHolder>
<meta name="apple-touch-fullscreen" content="yes">
 <asp:PlaceHolder ID="noindex" runat="server"></asp:PlaceHolder>
<%--<meta property="og:site_name" content="hotel24.ru">
<meta property="og:email" content="hotel24@yandex.ru">

 <meta property="og:type" content="website" >--%>
<asp:PlaceHolder ID="css" runat="server"></asp:PlaceHolder>
 <link rel="stylesheet" href="/mycss_v10.css">

<link rel="dns-prefetch" href="https://avatars.mds.yandex.net">
<link rel="preconnect" href="https://avatars.mds.yandex.net">
<link rel="shortcut icon" href="~/favicon.ico" type="image/x-icon" >
<meta name="apple-mobile-web-app-capable" content="yes" >

</head>

 <body class="sidebar-hidden">

<div class="container">

      <header>
        <nav class="navbar">
          <div class="nav-section nav-left">
            <button aria-label="menu" class="nav-button menu-button">
               <i class="menu"></i>
            </button>
            <a href="https://www.hotel24.ru" class="nav-logo" id="logo_link" runat="server" >
              <img src="/logo-mid.png" alt="Hotel24 — гостиницы рядом со мной" class="logo-image" id="logo" runat="server" />
           </a>
          </div>

          <div class="nav-section">
            <button aria-label="search" class="nav-button search-back-button" id="search-back-button">
              <i class="arrow-thick-left"></i>
            </button>
          </div>

          <div class="nav-section nav-center">
            <form action="#" class="search-form autocomplete">

              <asp:PlaceHolder ID="input_form" runat="server"></asp:PlaceHolder>

                <button aria-label="nav" class="nav-button search-button">
                <i class="search"></i>
              </button>
            </form>

          </div>

          <div class="nav-section nav-right">
            <button aria-label="nav" class="nav-button search-button" id="search-button">
              <i class="search"></i>
            </button>
            <button aria-label="moon" class="nav-button theme-button mobile-none">
             <i class="moon"></i>
            </button>

          </div>
        </nav>
      </header>

      <div class="main-layout">
        <div class="screen-overlay"></div>
         <div class="overlay-do overlay-do-hide"></div>

  <aside class="sidebar" aria-labelledby="filters-heading">
        <h2 class="hide">Параметры поиска</h2>
          <div class="nav-section nav-left">
            <button aria-label="Name" class="nav-button menu-button">
              <i class="uil uil-bars"></i>
            </button>
       <%--     <a href="#" class="nav-logo">
              <img src="/logo-mid.png" alt="Logo" class="logo-image" />

            </a>--%>
          </div>

          <nav class="links-container">
       <asp:PlaceHolder ID="left_sort_menu" runat="server"></asp:PlaceHolder>

          <div class="link-section mobile-none">
            <asp:PlaceHolder ID="navig" runat="server"></asp:PlaceHolder>

            <div class="section-separator"></div>
            <asp:PlaceHolder ID="cities" runat="server"></asp:PlaceHolder>

          </div>
     </nav>

        </aside>

  <main class="content-wrapper" id="container">

<h1 class="page-title"><asp:PlaceHolder ID="h1" runat="server"></asp:PlaceHolder></h1>

      <asp:PlaceHolder ID="pre_snipet_div" runat="server"></asp:PlaceHolder>
        <asp:PlaceHolder ID="snipet" runat="server"></asp:PlaceHolder>

            <asp:PlaceHolder ID="promo" runat="server"></asp:PlaceHolder>

 <asp:PlaceHolder ID="place_filters" runat="server"></asp:PlaceHolder>

  <asp:PlaceHolder ID="maps" runat="server"></asp:PlaceHolder>

<asp:PlaceHolder ID="cards" runat="server"></asp:PlaceHolder>

<asp:PlaceHolder ID="pagination" runat="server"></asp:PlaceHolder>
   <asp:PlaceHolder ID="date_form" runat="server"></asp:PlaceHolder>

<div class="snipet">
 <asp:PlaceHolder ID="links_footer" runat="server"></asp:PlaceHolder>
 </div>

  </main>

</div>
</div>

 	 <asp:PlaceHolder ID="map_button_static" runat="server"></asp:PlaceHolder>

 <asp:PlaceHolder ID="script" runat="server"></asp:PlaceHolder>
  <asp:PlaceHolder ID="script_captcha" runat="server"></asp:PlaceHolder>

</body>
</html>

