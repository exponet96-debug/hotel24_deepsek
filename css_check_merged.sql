USE [z217499]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
/****** Объединённая процедура css_check (19.12.2026).

      Было три процедуры, которые вызывались цепочкой:
        css_check                 — принимает @json_request, проверяет [hotels_ru].dbo.history,
                                    дальше сам собирает ответ и отдаёт JSON;
          -> css_check_output_loop — листает страницы выдачи (page_token), подбирает диапазоны
                                    цены и радиус, копит отели во временной таблице;
            -> css_check_output    — один запрос к hotels/search (whitelabel-api Яндекс
                                    Путешествий через sp_OACreate), возвращает ответ.

      Теперь это одна процедура css_check: её сигнатура (@json_request) и результат
      прежние — внешние вызовы css_check работают как раньше. Код цикла и HTTP-запроса
      вставлен на место вызовов; имена переменных не менялись, кроме локальных:
        * @page   во вставленном HTTP-блоке  -> @next_page_token (его ведёт цикл);
        * @content во вставленном блоке       -> @response (его видит остальной код);
        * из цикла убраны повторные declare @cursor/@response/@latitude/@longitude
          (объявлены в css_check выше), @cursor в начале цикла = 1.

      Прежние css_check_output и css_check_output_loop оставлены в базе — на случай, если
      их зовут в обход css_check (их же вызывают update_yandex_* процедуры). Эту
      процедуру можно накатить и проверить/сравнить, а старые удалить после.
   ******/
CREATE OR ALTER PROCEDURE [dbo].[css_check]
    @json_request VARCHAR(MAX)
AS
BEGIN
SET NOCOUNT ON;

	 declare @response varchar(max) ='{[]}'
	 declare @cursor int = 0

	 
	    	declare @utm as varchar(100) = 	
										cast(datepart(hh,getdate()) as varchar(20))+'_'+
										cast(datepart(mi,getdate()) as varchar(20)) +'_'+
										cast(datepart(day,getdate()) as varchar(20))+'_'+
										cast(datepart(month,getdate()) as varchar(20))+'_search'  

		
		declare @date_diff int = datediff(day,cast( json_value(@json_request,'$.checkinDate') as date),cast( json_value(@json_request,'$.checkoutDate') as date))
										 
--set @json_request =   replace(replace(replace(replace(replace(@json_request,'s_min_price','min_price'),'s_max_price','max_price'),'s_stars','stars'),'s_meal_type','meal_type'),
--'s_amenities','amenities')


 set  @json_request  =

'{'+
'"accomm_type":"'+json_value(@json_request,'$.accomm_type')+'",'+
'"s_type_hotel":"'+json_value(@json_request,'$.s_type_hotel')+'",'+
'"uid":"'+json_value(@json_request,'$.uid')+'",'+
'"yaid":"'+json_value(@json_request,'$.yaid')+'",'+
'"city":"'+json_value(@json_request,'$.city')+'",'+
'"location":"'+json_value(@json_request,'$.location')+'",'+
'"checkinDate": "'+json_value(@json_request,'$.checkinDate')+'",'+
'"checkoutDate": "'+json_value(@json_request,'$.checkoutDate')+'",'+
'"adults": "'+json_value(@json_request,'$.adults')+'",'+
'"childrenAges":"'+json_value(@json_request,'$.childrenAges')+'",'+
'"page":"'+json_value(@json_request,'$.page')+'",'+
'"latitude":"'+json_value(@json_request,'$.latitude')+'",'+
'"longitude":"'+json_value(@json_request,'$.longitude')+'",'+
'"location_":"Куйбышева в Екатеринбурге","yaid":"213",'+
'"sort":"'+json_value(@json_request,'$.sort')+'",'+
 '"amenities":"'+json_value(@json_request,'$.s_amenities')+'",'+
'"meal_type":"'+json_value(@json_request,'$.s_meal_type')+'",'+
'"stars":"'+json_value(@json_request,'$.s_stars')+'",'+
'"min_price":"'+json_value(@json_request,'$.s_min_price')+'",'+
'"max_price":"'+  json_value(@json_request,'$.s_max_price')   +    '"}'


if not exists (select 1 from [hotels_ru].dbo.history where [uid] = json_value (@json_request,'$.uid'))
		  begin

--if json_value(@json_request,'$.city') <> '-Санкт-Петербург' begin

 SET NOCOUNT ON;
	set @cursor = 1
 declare @next_page_token as varchar(500) =''
 declare @radius int = 2

 	DECLARE @mygeo AS geography;
	
	set @mygeo = 
	
	--case when json_value (@json_request,'$.longitude') <>'0' then
	  geography::STGeomFromText(N'POINT('+json_value (@json_request,'$.longitude')+' '+json_value (@json_request,'$.latitude')+')', 4326) 
 
	--  end

--set @json_request = json_modify(@json_request, '$.max_price', '1000')

	
  DECLARE @tabs TABLE (
						hotel_id bigint,
						dist float,
						price int,
						hotel_name varchar(500),
						guest_review varchar(500),
						latitude varchar(100),
						longitude varchar(100),
						type_hotel varchar(100),
						city varchar(100),
						stars varchar(100),
						images nvarchar(800),
						images_all varchar(max),
						[address]  varchar(max),
						main_info varchar(max),
						url_ nvarchar(max),
						point geography,
						street_id int,
						currency varchar(20),
						rating varchar (100),
						meal_type varchar (100),
						total_review_count varchar (100),
						cancellation varchar (500),
						discount varchar (500)
						);




 
	 WHILE  @cursor < 15

	begin 

	--WAITFOR DELAY '00:00:00.100';
SET NOCOUNT ON;

  
declare	@bbox varchar(max) 
 
declare	@accomm_type varchar(500)  ='&accomm_type='+[dbo].[URLDecode](json_value(@json_request,'$.accomm_type'))+'&'

declare	@stars nvarchar(500)  = case when json_value(@json_request,'$.stars') is not null then 
case when json_value(@json_request,'$.stars') ='-1' then ''
else '&stars='+json_value(@json_request,'$.stars')+'&' 
end
 else '
 ' end

declare	@checkin varchar(200) =json_value(@json_request,'$.checkinDate')
declare	 @checkout varchar(200) = json_value(@json_request,'$.checkoutDate')
declare	 @adult varchar(20) = json_value(@json_request,'$.adults')
declare	 @chidrenages varchar(100) = json_value(@json_request,'$.childrenAges')
declare	 @min_price varchar(100) = json_value(@json_request,'$.min_price')
declare	  @max_price varchar(100) = json_value(@json_request,'$.max_price')
declare	  @yaid varchar(100) = json_value(@json_request,'$.yaid') 
declare	  @latitude float = json_value(@json_request,'$.latitude') 	
declare	  @longitude float = json_value(@json_request,'$.longitude') 	 
	
	       declare @LastResultCode int
			Declare @Object as Int;
			DECLARE @tvResponse TABLE (Response nvarchar(MAX));
			declare @ResponseText as  varchar(max) = '[]'


		 

		declare @order_by  as varchar(100) =  '&order_by=price-asc&'
			--declare @accomm_type as varchar(100) =  ''
			--declare @stars as varchar(100) =  ''
	

              declare @url as nvarchar(800)


       set @checkin = case when json_value(@json_request,'$.checkinDate') ='-1' then
	   
	     cast(format(dateadd(day,1,getdate()),'yyyy-MM-dd') as varchar(100)) 
	   else json_value(@json_request,'$.checkinDate') 
	   end
		 
          set @checkout = case when json_value(@json_request,'$.checkoutDate') ='-1' then
	   
	     cast(format(dateadd(day,2,getdate()),'yyyy-MM-dd') as varchar(100)) 
	   else json_value(@json_request,'$.checkoutDate') 
	   end


		 if @min_price ='0' begin set @min_price ='1'  end
	 
         set @bbox =  [dbo].[get_bbox_from_coordinate](
		 @latitude,
		 @longitude,
		@radius
		 )


		 set @max_price =

		 cast( cast( @max_price as int) *
        datediff(day,json_value(@json_request,'$.checkinDate'),json_value(@json_request,'$.checkoutDate'))

		as varchar(100))

		 set @min_price =

		 cast( cast( @min_price as int) *
        datediff(day,json_value(@json_request,'$.checkinDate'),json_value(@json_request,'$.checkoutDate'))

		as varchar(100))
 

         set @bbox= 'bbox='+ replace(replace(replace(@bbox,'],[','~'),'[[',''),']]','')

		-- set @bbox= case when @latitude ='-1' then '' else @bbox end
 

			set @url  =
			'http://whitelabel-api.travel.yandex-net.ru/hotels/search/?'
	 	+@bbox+
			 +@accomm_type+
			 +@stars+
			+@order_by+
			'&geo_id=213&checkin_date='+@checkin + '&children_ages='+@chidrenages+
			'&checkout_date='+@checkout +'&adults='+@adult+'&page_limit=50&min_price='+@min_price+'&max_price='+@max_price+'&images_limit=10'
			+'&'+ @next_page_token

 
			Exec sp_OACreate 'Msxml2.ServerXMLHTTP.6.0', @Object OUT;
			Exec sp_OAMethod @Object, 'open', NULL,  
			'get',@url,  'false',null, null
			

			--EXEC sp_OAMethod @Object, 'setRequestHeader', NULL, 'X-User-IP','46.138.247.181'
			-- Токен Яндекс.Путешествий. В исходной css_check_output он был зашит строкой; в
			-- репозиторий секрет не кладём (GitHub push protection блокирует пуш), поэтому
			-- здесь плейсхолдер: при накатке подставьте токен из css_check_output.
			EXEC sp_OAMethod @Object, 'setRequestHeader', NULL, 'Authorization','OAuth <YANDEX_OAUTH_TOKEN>'
			EXEC sp_OAMethod @Object, 'send', null, ''
			INSERT INTO @tvResponse (Response)
			EXEC @LastResultCode = sp_OAGetProperty @Object, 'responseText' 
			Exec sp_OADestroy @Object
			SELECT @ResponseText = Response FROM @tvResponse

        

		    set @response = @ResponseText
	-- select @response
	--select  json_value( @response,'$.next_page_token')
	if isjson(@response) = 1 begin

 if cast(json_value(@response,'$.next_page_token') as  int) > 0 and (select count(*)  from openjson(json_query(@response,'$.hotel_snippets')))=20

begin
set @next_page_token  = '&page_token='+json_value(@response,'$.next_page_token') 
end

	

	 insert into @tabs  (
						hotel_id  ,
						dist  ,
						price  
						,hotel_name  
						 
						, latitude   
						, longitude  
						,type_hotel   
						,city   
						,stars 
						,images 
						,images_all
						 ,[address]  
						--main_info  ,
						,url_  
						--point  ,
						--street_id  ,
						,currency  
						,rating    
						,meal_type 
						,total_review_count
						,cancellation
						,discount
		               )
--[dbo].stars_function( tb.stars )
 select 
 json_value(value,'$.hotel_id') 
 ,  
 geography::STGeomFromText(N'POINT('+ json_value(json_query(value,'$.location'),'$.lon')+' '+ json_value(json_query(value,'$.location'),'$.lat')+')', 4326).STDistance(@mygeo)
  

 ,json_value(value,'$.top_offers[0].price.value')
,replace(json_value(value,'$.name'),'"','')
 
,json_value(json_query(value,'$.location'),'$.lat')
,json_value(json_query(value,'$.location'),'$.lon')
,json_value(value,'$.accomm_type')
,json_value(json_query(json_query(value,'$.location'),'$.settlement'),'$.name')
,json_value(value,'$.stars') 
,json_value(value,'$.images[0].url_template')
,json_query(value,'$.images')
,json_value(json_query(value,'$.location'),'$.address')
, json_value(value,'$.landing_url') 
, json_value(value,'$.top_offers[0].price.currency')
, json_value(value,'$.rating')
 ,case when json_value(value,'$.top_offers[0].meal_type.name') is not null then json_value(value,'$.top_offers[0].meal_type.name') else '' end
 ,json_value(value,'$.total_review_count')
 ,
 case when json_query(value,'$.top_offers[0].cancellation') is not null 
 then json_query(value,'$.top_offers[0].cancellation') else '' end
 ,
 case when 	 json_value(json_query(json_query(value,'$.top_offers[0]'),'$.discount'),'$.strikethrough_price')  is not null 
 then  json_value(json_query(json_query(value,'$.top_offers[0]'),'$.discount'),'$.strikethrough_price')  else null end


			  from openjson( json_query(@response,'$.hotel_snippets') )

          where json_value(value,'$.name') not in (select hotel_name from @tabs)
	  
	 end

   if @cursor < =5 begin
   set @json_request = json_modify(@json_request, '$.max_price', '3000')
      set @json_request = json_modify(@json_request, '$.min_price', '100')
   end

     if @cursor > 5 and  @cursor < 9 begin
   set @json_request = json_modify(@json_request, '$.max_price', '6000')
      set @json_request = json_modify(@json_request, '$.min_price', '3000')
   end

   if @cursor >= 9 begin
   set @json_request = json_modify(@json_request, '$.max_price', '20000')
  set @json_request = json_modify(@json_request, '$.min_price', '6000')
   end


	   
	if @cursor = 9 
	 and (select count(*) from @tabs)  <50
	 and @radius =2
	 begin set @radius = 4; set @cursor = 0 end 

	  if @cursor = 9 
	 and (select count(*) from @tabs)   <50
	 and @radius =4
	 begin set @radius = 5; set @cursor = 0 end 

	  if @cursor = 9 
	 and (select count(*) from @tabs)   <50
	 and @radius =5
	 begin set @radius = 6; set @cursor =0 end 

	  if @cursor = 9 
	 and (select count(*) from @tabs)   <50
	 and @radius =6
	 begin set @radius = 7; set @cursor = 0 end 


	 if @cursor = 9 
	 and (select count(*) from @tabs)   <50
	 and @radius =7
	 begin set @radius = 50; set @cursor = 0 end 


      
	  set @cursor = @cursor+1


	   

		if 
		
    ( (select min( dist) from @tabs) < 2000 
		 and (select count(*) from @tabs) > 120 
		 and @radius = 2) or 
  
  ( (select min( dist) from @tabs) < 3000 
		 and (select count(*) from @tabs) > 120
		 and @radius = 4)


		or  ( (select min( dist) from @tabs) < 4000 
		 and (select count(*) from @tabs) > 120
		 and @radius = 6)

		 or  ( (select min( dist) from @tabs) < 5000 
		 and (select count(*) from @tabs) > 120
		 and @radius = 7)


 
  BREAK

	   else

		  CONTINUE


          END

		 
		 

	set @response = ( select 
hotel_id,
 dist  ,
price
,hotel_name 
  
,latitude 
,longitude 
,type_hotel 
,city 
,stars 
,images 
,images_all
,[address]   
--main_info  ,
,url_
 
,currency
,rating
,meal_type
,total_review_count
,cancellation
,discount
						from @tabs  for json auto) 

    insert into [hotels_ru].dbo.history (json_,uid,date_,request) 
			select 
			@response,
			json_value (@json_request,'$.uid'),
			getdate(),
			@json_request


		--	end



--if json_value(@json_request,'$.city') = '-Санкт-Петербург' begin

-- exec css_check_output_loop_2  @json_request ,@response output 

--    insert into [hotels_ru].dbo.history (json_,uid,date_,request) 
--			select 
--			@response,
--			json_value (@json_request,'$.uid'),
--			getdate(),
--			@json_request


--			end




  end





    if  exists (select 1 from [hotels_ru].dbo.history where [uid] = json_value (@json_request,'$.uid'))
		  begin
		 set @response  = (select top 1 json_ from [hotels_ru].dbo.history where [uid] = json_value (@json_request,'$.uid'))
	
	end


	--------------------amenitity

	declare @tb1 table (parking varchar(100),[pool] varchar(100),gym varchar(100),air varchar(100),wifi varchar(100),line_beach varchar(100),main_info_tb varchar(500) )

	insert into @tb1 (parking,[pool],gym,air,wifi,line_beach,main_info_tb ) 
 select 
 
			case when main_info like '%Парковка%' then 'Парковка' else null end
			,case when main_info like '%Бассейн%' then 'Бассейн' else null end
			,case when main_info like '%Тренажёрный зал%' then 'Тренажёрный зал' else null end
			,case when main_info like '%Кондиционер в номере%' then 'Кондиционер в номере' else null end
			,case when main_info like '%Wi-Fi%' then 'Wi-Fi' else null end
			,  case 
			when main_info like '%Пляжная линия: 1-я линия%' then 'Пляжная линия: 1-я линия'
			when main_info like '%Пляжная линия: 2-я линия%' then 'Пляжная линия: 2-я линия'
			when main_info like '%Пляжная линия: 3-я линия%' then 'Пляжная линия: 3-я линия'
			else null end
			,main_info
			from openjson (@response) inner join hotels_ru.dbo.hotels_select on 
			json_value(value,'$.hotel_id') = hotels_ru.dbo.hotels_select.hotel_id
	---------price
	


 declare @min_price_table as bigint   
declare @max_price_table as bigint   
declare @price_step  as int   
declare @datediff as int = datediff(day,json_value (@json_request,'$.checkinDate'),json_value (@json_request,'$.checkoutDate')  )


 

set @min_price_table  = (select min(cast(json_value(value,'$.price')as int))  from  openjson(@response))  
set @max_price_table  = (select max( cast(json_value(value,'$.price') as int))+100 from  openjson(@response))
set @price_step    =  @max_price_table / 6

if @price_step <= @min_price_table
begin 
    set @price_step = round(@min_price_table+@min_price_table/4,+1)  

end 

SET @max_price_table  = round(@max_price_table, -1) 
SET @min_price_table  = round(@min_price_table, -1)  

declare @price_from int =0   
declare @price_to as int  = 0  
--declare @price_filter  as varchar(max) =''   
declare @currency as varchar(200) = ''--(select top 1 currency from @tb1)
 declare @price_filter table (price_from varchar(100),price_to varchar(100))
 

WHILE @price_to  < @max_price_table 
BEGIN       
set @price_from =@price_to;  
set @price_to  =  round(@price_to + @price_step ,-1)  

 if exists (select 1 from openjson(@response) where json_value(value,'$.price') >= @price_from and json_value(value,'$.price')  <= @price_to) begin

insert into @price_filter 
select cast(@price_from  as varchar(100)), cast(@price_to  as varchar(100))
 end

 end

  
 
	---price--end

declare @tb_main table (content varchar(max)) 

 

 insert into @tb_main (content)


select  
			 '{'+
			 '"address":"'+json_value(value,'$.address') +'"'+
	',"price":"'+  json_value(value,'$.price')   +'"'+
	',"hotel_name":"'+   replace(replace(replace(replace(json_value(value,'$.hotel_name'),'\',''),'''',' '),'?',''),CHAR(9),'') +'"'+
	',"images":"'+replace(json_value(value,'$.images'),'%s','L')+'"' +
	',"url_":"'+ 

	case when json_value (@json_request,'$.city') ='---' then

	'/hotel/'+  json_value(value,'$.hotel_id') +'?'

	else

 	LEFT( json_value(value,'$.url_') , CHARINDEX('?',  json_value(value,'$.url_') ) - 1) +'/?'
	 
		 end
		 +
	'adults='+json_value(@json_request ,'$.adults')+
	'&affiliate_clid=2846259'+
	'&affiliate_vid=s_'+ case when city is not null then city else @utm end+
	'&checkinDate='+json_value(@json_request ,'$.checkinDate')+
    '&checkoutDate='+json_value(@json_request ,'$.checkoutDate')+
	'&childrenAges='+json_value(@json_request ,'$.childrenAges')+
	'&erid=5jtCeReNx12oajjGdv7hBCK'
	
	
	+'"'+
	',"city":"'+ json_value(value,'$.city') +'"'+
	',"type_hotel":"'+ json_value(value,'$.type_hotel') +'"'+
	',"currency":"'+ json_value(value,'$.currency') +'"'+
	',"stars":"'+ json_value(value,'$.stars') +'"'+
	 ',"rating":"'+ json_value(value,'$.rating') +'"'+
	 --	 ',"req_info":"'+ json_value(value,'$.rating') +'"'+
	  ',"total_review_count":"'+ json_value(value,'$.total_review_count') +'"'+
	 ',"meal_type":"'+ json_value(value,'$.meal_type') +'"'+
		',"guest_review":"' +  case when  guest_review is not null then  guest_review else '' end +'"'+
	',"main_info":"' +  case when replace( main_info,'Оплата картой','') is not null then replace( main_info,'Оплата картой','') else '' end   +'"'+
case when json_value(value,'$.dist') is not null then  ',"dist":"'+  
				
 	+   case when cast(json_value(value,'$.dist')as float)/1000 <= 2 then 
					CAST(  cast(  ( (cast( json_value(value,'$.dist')as float)/1000)/5*60) as   decimal(5,0)) as varchar (100)) + ' минут пешком'
					else 
  
					CAST(  cast(  ( (cast(json_value(value,'$.dist') as float)/1000)) as   decimal(5,0)) as varchar (100)) + ' км'
					end 


				  +'"'  else '' end
			 
			  +'}' as rr


from openjson(@response)  
			inner join   [hotels_ru].[dbo].hotels_select on
			  [hotels_ru].[dbo].hotels_select.hotel_id=  cast(json_value(value,'$.hotel_id') as bigint)






	
		
		select  '[{"count_":'+
		
		 
		
	  cast (  (select ceiling(cast(count(*) as float)/cast(50 as float))  from openjson(@response)
	  	inner join   [hotels_ru].[dbo].hotels_select on
			  [hotels_ru].[dbo].hotels_select.hotel_id=  cast(json_value(value,'$.hotel_id') as bigint)

	where  
	
	 ( ( json_value(value,'$.hotel_name') is not null and json_value (@json_request,'$.amenities') ='-1' ) or (main_info like '%'+json_value (@json_request,'$.amenities')+'%'  and json_value (@json_request,'$.amenities')<> '-1') )  
		  
		  and  ((json_value(value,'$.type_hotel') = json_value (@json_request,'$.s_type_hotel') and json_value (@json_request,'$.s_type_hotel') <> '-1' ) 
		   or ((json_value (@json_request,'$.s_type_hotel') ='-1') and  json_value(value,'$.hotel_name') is not null))

		   and
		     ((json_value(value,'$.stars') = json_value (@json_request,'$.stars') and json_value (@json_request,'$.stars') <> '-1' ) 
		   or ((json_value (@json_request,'$.stars') ='-1') and  json_value(value,'$.hotel_name') is not null))

		       and
	 	     ((json_value(value,'$.meal_type') = json_value (@json_request,'$.meal_type') and json_value (@json_request,'$.meal_type') <> '-1' ) 
		    or ((json_value (@json_request,'$.meal_type') ='-1') and  json_value(value,'$.hotel_name') is not null))
		   
            and cast(json_value(value,'$.price') as int) >= cast(json_value (@json_request,'$.min_price') as int)
		     and cast(json_value(value,'$.price') as int) <= cast(json_value (@json_request,'$.max_price') as int)
	  
	  
	  ) as varchar(100))
		
	 +
		
		'},{"hotels":['+

			case when exists  (select 1   from openjson(@response)
			 	inner join   [hotels_ru].[dbo].hotels_select on
			  [hotels_ru].[dbo].hotels_select.hotel_id=  cast(json_value(value,'$.hotel_id') as bigint)

			  where 
		  
		  ( ( json_value(value,'$.hotel_name') is not null and json_value (@json_request,'$.amenities') ='-1' ) or (main_info like '%'+json_value (@json_request,'$.amenities')+'%'  and json_value (@json_request,'$.amenities')<> '-1') )  
		  
		 and  ((json_value(value,'$.type_hotel') = json_value (@json_request,'$.s_type_hotel') and json_value (@json_request,'$.s_type_hotel') <> '-1' ) 
		   or ((json_value (@json_request,'$.s_type_hotel') ='-1') and  [hotels_ru].[dbo].hotels_select.id is not null))

		   and
		     ((json_value(value,'$.stars') = json_value (@json_request,'$.stars') and json_value (@json_request,'$.stars') <> '-1' ) 
		   or ((json_value (@json_request,'$.stars') ='-1') and  json_value(value,'$.hotel_name') is not null))

		       and
	 	     ((json_value(value,'$.meal_type') = json_value (@json_request,'$.meal_type') and json_value (@json_request,'$.meal_type') <> '-1' ) 
		    or ((json_value (@json_request,'$.meal_type') ='-1') and  json_value(value,'$.hotel_name') is not null))
		   
            and cast(json_value(value,'$.price') as int) >= cast(json_value (@json_request,'$.min_price') as int)
		     and cast(json_value(value,'$.price') as int) <= cast(json_value (@json_request,'$.max_price') as int)
 
 )
		 then
		


	

			stuff((  select      ',{'+
    '"address":"'+replace(json_value(value,'$.address'),'"','') +'"'+
	',"price":"'+  json_value(value,'$.price')   +'"'+

	 + ',"discount":'+case when json_value(value,'$.discount') is not null then  '"' +json_value(value,'$.discount')+'"' else '""' end+

	',"hotel_name":"'+   replace(replace(replace(replace(json_value(value,'$.hotel_name'),'\',''),'''',' '),'?',''),CHAR(9),'') +'"'+
	',"images":"'+  case when images  is not null then  replace(images,'%s','L') else 'https://www.hotel24.ru/nohotelphotoxl-1f1f3b4f5d5f0853.svg' end+ '"' +
	',"url_":"'+ 

	case when json_value (@json_request,'$.city') ='---' then

	'/hotel/'+  json_value(value,'$.hotel_id') +'?'

	else

 	LEFT( json_value(value,'$.url_') , CHARINDEX('?',  json_value(value,'$.url_') ) - 1) +'/?'
	 
		 end
		 +
	'adults='+json_value(@json_request ,'$.adults')+
	'&affiliate_clid=2846259'+
	'&affiliate_vid=s_'+ case when city is not null then city else @utm end+
	'&checkinDate='+json_value(@json_request ,'$.checkinDate')+
    '&checkoutDate='+json_value(@json_request ,'$.checkoutDate')+
	'&childrenAges='+json_value(@json_request ,'$.childrenAges')+
	'&erid=5jtCeReNx12oajjGdv7hBCK'
	
	
	+'"'+
	',"city":"'+ case when json_value(value,'$.city') is not null then   json_value(value,'$.city') else '' end +'"'+
	',"type_hotel":"'+ json_value(value,'$.type_hotel') +'"'+
	',"currency":"'+ json_value(value,'$.currency') +'"'+
	',"stars":"'+ case when json_value(value,'$.stars') is not null then json_value(value,'$.stars') else '' end  +'"'+
	 ',"rating":"'+ case when json_value(value,'$.rating') is not null then json_value(value,'$.rating') else '' end +'"'+
	 --	 ',"req_info":"'+ json_value(value,'$.rating') +'"'+
	  ',"total_review_count":"'+ case when json_value(value,'$.total_review_count') is not null then json_value(value,'$.total_review_count')  else '' end+'"'+
	 ',"meal_type":"'+ case when json_value(value,'$.meal_type') is not null then json_value(value,'$.meal_type') else '' end+'"'+
	',"guest_review":"' +  case when  guest_review is not null then  guest_review else '' end +'"'+
	',"main_info":"' +  case when main_info is not null then
	case when replace( main_info,'Оплата картой','') is not null then replace( main_info,'Оплата картой','') else '' end  
	else '' end+
	 +'"'+

case when json_value(value,'$.dist') is not null then  ',"dist":"'+  
				

				 
					+   case when cast(json_value(value,'$.dist')as float)/1000 <= 2 then 
					CAST(  cast(  ( (cast( json_value(value,'$.dist')as float)/1000)/5*60) as   decimal(5,0)) as varchar (100)) + ' минут пешком'
					else 
  
					CAST(  cast(  ( (cast(json_value(value,'$.dist') as float)/1000)) as   decimal(5,0)) as varchar (100)) + ' км'
					end 


				  +'"'  else '' end
			 
			  +'}'
			  
			  from openjson(@response)  
			inner join   [hotels_ru].[dbo].hotels_select on
			  [hotels_ru].[dbo].hotels_select.hotel_id=  cast(json_value(value,'$.hotel_id') as bigint)
			 --  inner join @tb_end2 as tb on  [hotels_ru].[dbo].hotels_select.hotel_id =  tb.hotel_id
 
           where

		  -- [hotels_ru].[dbo].hotels_select.hotel_id= (select max(tbr.hotel_id) from  [hotels_ru].[dbo].hotels_select as tbr where tbr.address =[hotels_ru].[dbo].hotels_select.address)

		---   len(json_value(value,'$.hotel_name')) <55  

	    ( ( json_value(value,'$.hotel_name') is not null and json_value (@json_request,'$.amenities') ='-1' ) or (main_info like '%'+json_value (@json_request,'$.amenities')+'%'  and json_value (@json_request,'$.amenities')<> '-1') )  
		  
		 and  ((json_value(value,'$.type_hotel') = json_value (@json_request,'$.s_type_hotel') and json_value (@json_request,'$.s_type_hotel') <> '-1' ) 
		   or ((json_value (@json_request,'$.s_type_hotel') ='-1') and  [hotels_ru].[dbo].hotels_select.id is not null))

		   and
		     ((json_value(value,'$.stars') = json_value (@json_request,'$.stars') and json_value (@json_request,'$.stars') <> '-1' ) 
		   or ((json_value (@json_request,'$.stars') ='-1') and  json_value(value,'$.hotel_name') is not null))

		       and
	 	     ((json_value(value,'$.meal_type') = json_value (@json_request,'$.meal_type') and json_value (@json_request,'$.meal_type') <> '-1' ) 
		    or ((json_value (@json_request,'$.meal_type') ='-1') and  json_value(value,'$.hotel_name') is not null))
		   
            and cast(json_value(value,'$.price') as int) >= cast(json_value (@json_request,'$.min_price') as int)
		     and cast(json_value(value,'$.price') as int) <= cast(json_value (@json_request,'$.max_price') as int)

	 

			   order by 

			    case  when  json_value(@json_request,'$.sort') ='dest_asc' then cast(json_value(value,'$.dist') as float) end asc,
				case   when json_value(@json_request,'$.sort')='price_asc' then  cast(json_value(value,'$.price') as float) end asc,
				case    when json_value(@json_request,'$.sort') ='price_desc' then  cast(json_value(value,'$.price') as float) end desc 


		 	OFFSET ((cast(json_value(@json_request,'$.page') as int) - 1) * 50) ROWS
											   FETCH NEXT 50 ROWS ONLY
			  
			   for xml path(''), type ).value('.', 'varchar(max)'), 1, 1, '')

			   else '{}' end

			   +']},'+
			   
			   
			   +'{"type_hotel":['+
			   
			   stuff((  select  distinct

			 ',{'+
			 '"count_":'+ cast(count(1) as varchar(20))+  
			  ',"type_hotel":"'+ json_value(value,'$.type_hotel')+'"'+
			   ',"id":"'+ 
			  case 
					when json_value(value,'$.type_hotel') ='Гостиница' then 'hotel'
					when json_value(value,'$.type_hotel') ='Хостел' then 'hostel'
					when json_value(value,'$.type_hotel') ='Санаторий' then 'sanatorium'
					when json_value(value,'$.type_hotel') ='Дом Отдыха' then 'holiday-home'
			   else 'hotel' end
			   +'"'
			 +'}'
			 from openjson(@response)    
			 
			 group by json_value(value,'$.type_hotel')
			 --,json_value(value,'$.hotel_id')  having(json_value(value,'$.hotel_id')<> max(json_value(value,'$.hotel_id')))

			    for xml path(''), type ).value('.', 'varchar(max)'), 1, 1, '')
			   
			   +']},'+



				   
				    +
         '{"price_filter":['+

		 case when exists (select 1 from @price_filter ) then
			   
			    stuff((  select ',{"price_from":"' + price_from+'","price_to":"'+price_to+'"}' 
				from @price_filter where price_from > case when   @date_diff > 1 then 0 else -1 end
			   
			    for xml path(''), type ).value('.', 'varchar(max)'), 1, 1, '')

				else  ''  end
				
			   
			   
			   +']},'

			   +
		   '{"stars":['+

		case when exists(select 1   from openjson(@response) where  json_value(value,'$.stars') is not null) then

				    stuff((  select   

			 ',{'+
			 '"count_":'+ cast(count(*) as varchar(20))+  
			  ',"stars":"'+ json_value(value,'$.stars')+'"}'

				   	 from openjson(@response) where  json_value(value,'$.stars') is not null group by json_value(value,'$.stars')

					
					     for xml path(''), type ).value('.', 'varchar(max)'), 1, 1, '')

						  else '' end

				   +']}'


				   			   
			   +',{"meal_type":['+

			     case when  exists (select 1  from openjson(@response) 
			 where json_value(value,'$.meal_type') <> '')  then
			   
			   stuff((  select   

			 ',{'+
			 '"count_":'+ cast(count(*) as varchar(20))+  
			  ',"meal_type":"'+ json_value(value,'$.meal_type')+'"'+
			   ',"id":"'+  json_value(value,'$.meal_type')   +'"'
			 +'}'
			 from openjson(@response) 
			 where json_value(value,'$.meal_type') <> ''
			 group by json_value(value,'$.meal_type')

			    for xml path(''), type ).value('.', 'varchar(max)'), 1, 1, '')

				else '' end
			   
			   +']}'+


			   	   +',{"amenities":['+

				    case when  exists (select 1 from @tb1 where line_beach is not null )  then
			   
			   stuff((  select   

			 ',{'+
			 '"count_":'+ cast(count(*) as varchar(20))+  
			  ',"amenities":"'+ line_beach+'"'+
			   ',"id":"'+  line_beach   +'"'
			 +'}'
			 from @tb1
			 where line_beach <> ''
			 group by line_beach


             for xml path(''), type ).value('.', 'varchar(max)'), 1, 1, '')

			 else '' end

			+ case when  exists (select 1 from @tb1 where line_beach is not null )  then ',' else '' end

			 --Парковка
			 +

 case when  exists (select 1 from @tb1 where parking is not null )  then
 
 ( select  '{'+
			 '"count_":'+ cast(count(*) as varchar(20))+  
			  ',"amenities":"'+ parking+'"'+
			   ',"id":"'+  parking   +'"'
			 +'}'
 
 from @tb1 where   parking is not null 	group by parking)
 
 else '' end

  --интер
 + case when  exists (select 1 from @tb1 where wifi is not null )  then ',' else '' end

+ case when  exists (select 1 from @tb1 where wifi is not null )  then
 
 ( select  '{'+
			 '"count_":'+ cast(count(*) as varchar(20))+  
			  ',"amenities":"'+ wifi+'"'+
			   ',"id":"'+  wifi   +'"'
			 +'}' from @tb1 where   wifi is not null 	group by wifi)
 
 else '' end


   --air
+   case when  exists (select 1 from @tb1 where air is not null )  then ',' else '' end
+ case when  exists (select 1 from @tb1 where air is not null )  then
 
 ( select  '{'+
			 '"count_":'+ cast(count(*) as varchar(20))+  
			  ',"amenities":"'+ air+'"'+
			   ',"id":"'+  air   +'"'
			 +'}'from @tb1 where   air is not null 	group by air)
 
 else '' end


    --gym
+ case when  exists (select 1 from @tb1 where gym is not null )  then ',' else '' end
+ case when  exists (select 1 from @tb1 where gym is not null )  then
 
 ( select  '{'+
			 '"count_":'+ cast(count(*) as varchar(20))+  
			  ',"amenities":"'+ gym+'"'+
			   ',"id":"'+  gym   +'"'
			 +'}'from @tb1 where   gym is not null 	group by gym)
 
 else '' end


     --pool

+ case when  exists (select 1 from @tb1 where [pool] is not null )  then
 
 ( select  ',{'+
			 '"count_":'+ cast(count(*) as varchar(20))+  
			  ',"amenities":"'+ [pool]+'"'+
			   ',"id":"'+  [pool]   +'"'
			 +'}'
 
 from @tb1 where   [pool] is not null 	group by [pool])
 
 else '' end

 
 	   +']}'+

 ',{"nights":'+cast(@date_diff as varchar(20))+'}'
 
				   +']'

            --      +
			--   '{"count_filter":'+cast((select count(*)   from openjson(@response)
			--    where len(json_value(value,'$.hotel_name')) <55 and 
		  
		 --  ((json_value(value,'$.type_hotel') = json_value (@json_request,'$.s_type_hotel') and json_value (@json_request,'$.s_type_hotel') <> '-1' ) 
		 --  or ((json_value (@json_request,'$.s_type_hotel') ='-1') and  json_value(value,'$.hotel_name') is not null))

		 --and cast(json_value(value,'$.price') as int) >= cast(json_value (@json_request,'$.min_price') as int)
		 --   and cast(json_value(value,'$.price') as int) <= cast(json_value (@json_request,'$.max_price') as int)
			   
			--   ) as varchar(100))  +'}]'

			   
			   

		 



END
GO