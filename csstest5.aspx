 <%@ Page Title="Home Page" Language="VB"  Async="true" AutoEventWireup="true" CodeFile="csstest5.aspx.vb" Inherits="csstest5" %>
<!DOCTYPE html >
<html lang="ru" runat="server" id="mypage">
<head runat="server"><title></title>
<meta http-equiv="X-UA-Compatible" content="IE=edge">
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<meta name="mobile-web-app-capable" content="yes">
 
<asp:PlaceHolder ID="faq" runat="server"></asp:PlaceHolder>
<meta name="apple-touch-fullscreen" content="yes">
 <asp:PlaceHolder ID="noindex" runat="server"></asp:PlaceHolder>
<%--<meta property="og:site_name" content="hotel24.ru">  
<meta property="og:email" content="hotel24@yandex.ru">
 
 <meta property="og:type" content="website" >--%>
<asp:PlaceHolder ID="css" runat="server"></asp:PlaceHolder>
 <link rel="stylesheet" href="/mycss_v10.css">
  <style>

      .h-card .thumbnail {
    width: 36%;
    min-width: 36%;
    max-width: 36%;
    align-self: stretch;
    min-height: 150px;
    box-sizing: border-box;
    object-fit: cover;
    object-position: 50% 50%;
    background-color: #EEF1F5;
    position: relative;
    display: block;
}

      .thumbnail img,        /* или сам img.thumbnail, смотря что у вас в разметке */
.v-card .thumbnail {
    width: 100%;
    height: 100%;
    object-fit: cover!important;      /* критично — без этого будет растяжение */
    object-position: 50% 50%;
    display: block;
}

      .title {
    display: flex!important;
    align-items: center;
    gap: 8px;
}

.rating {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    min-width: 22px;
    height: 22px;
    padding: 0 6px;
    font-size: 12px;
    font-weight: 700;
    color: #fff;
    background-color: #14B814;
    border-radius: 10px;
    flex: none;
    white-space: nowrap;
    line-height: 1;
}

.recommend-heading {
    font-size: 20px;
    font-weight: 500;
    color: #333;
    line-height: 1.5;
}

.recommend-icon {
    margin-right: 6px;
}

.recommend-date {
    font-weight: 600;
    color: #1a1a1a;
}

.recommend-link {
    margin-left: 6px;
    color: #fff;
    background: #2266cc;
    padding: 3px 12px;
    border-radius: 20px;
    font-size: 14px;
    text-decoration: none;
    white-space: nowrap;
}

.recommend-link:hover {
    background: #1a52a3;
}

  </style>
 
<link rel="dns-prefetch" href="https://avatars.mds.yandex.net">
<link rel="preconnect" href="https://avatars.mds.yandex.net">
<link rel="shortcut icon" href="~/favicon.ico" type="image/x-icon" >
<meta name="apple-mobile-web-app-capable" content="yes" >
 
</head>

 <body class="sidebar-hidden">
      
<div class="container">
      <!-- Header / Navbar -->
      <header>
        <nav class="navbar">
          <div class="nav-section nav-left">
            <button aria-label="menu" class="nav-button menu-button">
               <i class="menu"></i>
            </button>
            <a href="https://www.hotel24.ru" class="nav-logo" id="logo_link" runat="server" >
              <img src="/logo-mid.png" alt="Hotel24" class="logo-image" id="logo" runat="server" />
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

      <!-- Main Layout -->
      <div class="main-layout">
        <div class="screen-overlay"></div>
         <div class="overlay-do overlay-do-hide"></div>
        
          <!-- Sidebar -->
  <aside class="sidebar" aria-labelledby="filters-heading">
         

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

 
        <asp:PlaceHolder ID="snipet" runat="server"></asp:PlaceHolder>
  

    
 
      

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

