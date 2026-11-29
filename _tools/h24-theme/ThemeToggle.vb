Imports System

Namespace HotelsApp

    ''' <summary>
    ''' Переключатель темы оформления: светлая и тёмная.
    '''
    ''' Зачем отдельный класс, а не разметка в шапке. Шапка на сайте не общий контрол, а
    ''' копия в каждой странице — шесть десятков одинаковых &lt;header class="site-header"&gt;,
    ''' поэтому кнопка, вписанная в каждую руками, разошлась бы при первой же правке. Одно
    ''' место на всех — та же причина, по которой правую часть шапки собирает
    ''' Accounts.HeaderAvatar, а не сами страницы.
    '''
    ''' Как это работает технически. На &lt;html&gt; ставится атрибут data-theme со значением
    ''' 'dark' или 'light'. Палитра тёмной темы лежит в footer.css: этот файл подключён в
    ''' &lt;head&gt; всех страниц, поэтому перекраска приходит раньше первой отрисовки, и
    ''' отдельного &lt;link&gt; в каждую страницу добавлять не нужно.
    '''
    ''' Скрипт стоит в шапке — то есть в самом начале &lt;body&gt;, до содержимого страницы.
    ''' Это важно: атрибут должен быть выставлен до того, как браузер впервые нарисует
    ''' страницу, иначе человек с тёмной темой увидит белое мигание при каждом переходе.
    '''
    ''' Что запоминается. Выбор человека — в localStorage по ключу h24_theme. Пока он
    ''' кнопку не нажимал, тема идёт за системной (prefers-color-scheme: dark) и меняется
    ''' вместе с ней: обработчик change висит на том же media-запросе.
    '''
    ''' Что будет без JavaScript. Страница останется светлой, кнопка будет нажиматься
    ''' вхолостую. Ничего не ломается, поэтому &lt;noscript&gt; и сообщения "включите JS"
    ''' здесь не нужны.
    '''
    ''' Ключ в localStorage с префиксом сайта: на домене hotel24.ru живут ещё kz. и
    ''' rabota. (см. OwnRefererHosts в Global.asax), и общий ключ вроде "theme" они бы
    ''' поделили между собой.
    ''' </summary>
    Public Class ThemeToggle

        ''' <summary>Ключ выбора темы в localStorage.</summary>
        Public Const StorageKey As String = "h24_theme"

        ''' <summary>
        ''' Разметка кнопки — одна на шапку и на мобильную панель. Различает их только CSS
        ''' (.theme-toggle в шапке и .mobile-nav-actions .theme-toggle в панели телефона).
        '''
        ''' Обе иконки лежат в разметке сразу, а показ переключает CSS по атрибуту на
        ''' &lt;html&gt;. Так кнопка не мигает при загрузке и не зависит от того, успел ли
        ''' выполниться скрипт: если он не выполнился, видна луна — та иконка, которая
        ''' обозначает действие "сделай тёмной".
        '''
        ''' Показывается всегда иконка ДЕЙСТВИЯ, а не текущего состояния: в светлой теме —
        ''' луна, в тёмной — солнце. Подписи в aria-label и title говорят то же словами.
        ''' </summary>
        Private Shared ReadOnly ButtonMarkup As String =
            "<button type='button' class='theme-toggle' onclick='h24ToggleTheme()' " &
            "aria-pressed='false' aria-label='Включить тёмную тему' title='Тёмная тема'>" &
            "<svg class='theme-toggle-moon' viewBox='0 0 24 24' fill='none' stroke='currentColor' " &
            "stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round' aria-hidden='true' focusable='false'>" &
            "<path d='M20.6 14.4A8.6 8.6 0 0 1 9.6 3.4a8.6 8.6 0 1 0 11 11z' />" &
            "</svg>" &
            "<svg class='theme-toggle-sun' viewBox='0 0 24 24' fill='none' stroke='currentColor' " &
            "stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round' aria-hidden='true' focusable='false'>" &
            "<circle cx='12' cy='12' r='4.2' />" &
            "<path d='M12 2.6v2.2M12 19.2v2.2M4.3 4.3l1.6 1.6M18.1 18.1l1.6 1.6M2.6 12h2.2M19.2 12h2.2M4.3 19.7l1.6-1.6M18.1 5.9l1.6-1.6' />" &
            "</svg>" &
            "</button>"

        ''' <summary>
        ''' Скрипт, который ставит тему до первой отрисовки. Возвращается вместе с кнопкой
        ''' (см. HeaderHtml), поэтому в страницах его подключать не нужно.
        '''
        ''' Внутри: применение темы, чтение сохранённого выбора, следование за системной
        ''' темой и aria-состояние кнопок. Всё в одной функции-обёртке: глобальным наружу
        ''' торчит только h24ToggleTheme, который зовёт onclick кнопки.
        ''' </summary>
        Public Shared Function BootScript() As String
            Return "<script>(function(){" &
                "var k='" & StorageKey & "';" &
                "function stored(){try{var v=localStorage.getItem(k);" &
                "return (v==='dark'||v==='light')?v:null;}catch(e){return null;}}" &
                "function system(){return (window.matchMedia&&" &
                "window.matchMedia('(prefers-color-scheme: dark)').matches)?'dark':'light';}" &
                "function apply(t,persist){" &
                "var el=document.documentElement;el.setAttribute('data-theme',t);" &
                "if(document.body){if(t==='dark'){document.body.classList.add('dark-mode');}" &
                "else{document.body.classList.remove('dark-mode');}}" &
                "if(persist){try{localStorage.setItem(k,t);}catch(e){}}" &
                "var dark=(t==='dark');" &
                "var msg=dark?'Включить светлую тему':'Включить тёмную тему';" &
                "var ttl=dark?'Светлая тема':'Тёмная тема';" &
                "var bs=document.querySelectorAll('.theme-toggle');" &
                "for(var i=0;i<bs.length;i++){bs[i].setAttribute('aria-pressed',dark?'true':'false');" &
                "bs[i].setAttribute('aria-label',msg);bs[i].setAttribute('title',ttl);}}" &
                "/* Правка контраста. Цвет текста в проекте задан в трёх независимых слоях:" &
                "   собранный Tailwind site.css, ручной footer.css и инлайн-стили страниц," &
                "   поэтому перечислить заранее все тёмные-на-тёмном нельзя. Здесь это" &
                "   закрывается на месте и только там, где текст УЖЕ нечитаем: если цвет" &
                "   темнее 95 по светимости и фон под ним тоже тёмный, цвет поднимается к" &
                "   светлому с сохранением оттенка (ссылка остаётся ссылкой, серое — серым)." &
                "   Элементы с нормальным контрастом не трогаются вовсе. */" &
                "function lum(r,g,b){return 0.2126*r+0.7152*g+0.0722*b}" &
                "function bgLum(el){var n=el;while(n&&n.nodeType===1){" &
                "var v=getComputedStyle(n).backgroundColor;" &
                "if(v&&v.indexOf('rgba(0, 0, 0, 0)')!==0&&v!=='transparent'){var q=v.match(/[\d.]+/g);" &
                "if(q&&!(q.length>3&&q[3]==='0')){return lum(q[0],q[1],q[2]);}}n=n.parentElement;}return 255;}" &
                "function fixContrast(){try{" &
                "if(document.documentElement.getAttribute('data-theme')!=='dark'||!document.body){return;}" &
                "var all=document.body.querySelectorAll('*');" &
                "for(var i=0;i<all.length;i++){var el=all[i];" &
                "if(el.children.length!==0){continue;}" &
                "var tx=el.textContent;if(!tx||!tx.replace(/\s+/g,'')){continue;}" &
                "var cs=getComputedStyle(el);" &
                "if(cs.visibility==='hidden'||cs.display==='none'){continue;}" &
                "var m=cs.color.match(/[\d.]+/g);if(!m){continue;}" &
                "if(lum(+m[0],+m[1],+m[2])>=95){continue;}" &
                "if(bgLum(el)>=95){continue;}" &
                "el.style.color='rgb('+Math.round(+m[0]*0.25+191)+','+Math.round(+m[1]*0.25+191)+','+Math.round(+m[2]*0.25+191)+')';" &
                "}}catch(e){}}" &
                "window.h24ToggleTheme=function(){" &
                "apply(document.documentElement.getAttribute('data-theme')==='dark'?'light':'dark',true);" &
                "fixContrast();};" &
                "apply(stored()||system(),false);" &
                "document.addEventListener('DOMContentLoaded',function(){" &
                "apply(document.documentElement.getAttribute('data-theme'),false);" &
                "fixContrast();setTimeout(fixContrast,1500);});" &
                "try{if(window.matchMedia){var mq=window.matchMedia('(prefers-color-scheme: dark)');" &
                "var onch=function(){if(!stored()){apply(system(),false);}};" &
                "if(mq.addEventListener){mq.addEventListener('change',onch);}" &
                "else if(mq.addListener){mq.addListener(onch);}}}catch(e){}" &
                "})();</script>"
        End Function

        ''' <summary>
        ''' То, что подставляется в шапку: скрипт и кнопка. Кнопка оказывается перед
        ''' значком посетителя — последней в правой группе шапки, рядом с избранным.
        ''' </summary>
        Public Shared Function HeaderHtml() As String
            Return BootScript() & ButtonMarkup
        End Function

        ''' <summary>
        ''' Кнопка для мобильной панели (Footer.ascx). Без скрипта: его уже отдала шапка,
        ''' а второй экземпляр выполнялся бы дважды на каждой странице.
        ''' </summary>
        Public Shared Function MobileButtonHtml() As String
            Return ButtonMarkup
        End Function

    End Class

End Namespace
