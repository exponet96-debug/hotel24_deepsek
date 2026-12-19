USE [z217499]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE OR ALTER PROCEDURE [dbo].[update_hotel_select]
AS
BEGIN

	SET NOCOUNT ON;
    SET TEXTSIZE -1


    DECLARE @city_id INT;
    DECLARE @id BIGINT;
    DECLARE @yaid BIGINT;
    DECLARE @checkin VARCHAR(100) = CAST(FORMAT(DATEADD(DAY,1,GETDATE()),'yyyy-MM-dd') AS VARCHAR(100));
    DECLARE @checkout VARCHAR(100) = CAST(FORMAT(DATEADD(DAY,2,GETDATE()),'yyyy-MM-dd') AS VARCHAR(100));
    DECLARE @latitude VARCHAR(100), @longitude VARCHAR(100);
    DECLARE @json_request VARCHAR(MAX), @response VARCHAR(MAX);

    -- Временная таблица для накопления данных
    DECLARE @table_ TABLE (
        hotel_id bigint, price int, images varchar(500), images_all varchar(max),
        url_ varchar(500), point geography, latitude varchar(200), longitude varchar(200),
        hotel_name varchar(500), stars varchar(500), [address] varchar(500), city varchar(500),
        currency varchar(50), type_hotel varchar(100), meal_type varchar(100),
        cancellation varchar(500), date_ datetime
    );

    -- 1. ВНЕШНИЙ ЦИКЛ: ПО ГОРОДАМ
    DECLARE contact_city CURSOR FOR  
    SELECT city_id FROM city WHERE exists(select 1 from parts where obl_center =city_id and country=162)
	             and exists (select 1 from area where area.city_id = city.city_id)
				 order by city_id desc
				 ;

    OPEN contact_city;   
    FETCH NEXT FROM contact_city INTO @city_id;

    WHILE @@FETCH_STATUS = 0  
    BEGIN 
        -- 2. ВНУТРЕННИЙ ЦИКЛ: ПО ОБЛАСТЯМ (AREA)
        DECLARE contact_cursor CURSOR FOR  
        SELECT id FROM area WHERE city_id = @city_id;

        OPEN contact_cursor;   
        FETCH NEXT FROM contact_cursor INTO @id;

        WHILE @@FETCH_STATUS = 0  
        BEGIN 
            WAITFOR DELAY '00:00:00:050';

            SELECT @yaid = yaid FROM city WHERE city_id = @city_id;
            SELECT @latitude = lat, @longitude = lng FROM area WHERE id = @id;

            SET @json_request = '{"accomm_type":"camping|glamping|hotel|hostel|holiday-home|tourist-resort|sanatorium","checkinDate": "'+@checkin+'","checkoutDate":"'+@checkout+'","adults":"2","childrenAges":"","uid":"","page":"","latitude":"'+@latitude+'","longitude":"'+@longitude+'","location_":"Куйбышева в Екатеринбурге","yaid":"213","sort":"dest_asc","min_price":"100","max_price":"50000"}'

SET NOCOUNT ON;

  
 declare @cursor int =1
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
	DELETE FROM @tabs;




 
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

set @checkin = json_value(@json_request,'$.checkinDate')
set @checkout = json_value(@json_request,'$.checkoutDate')
declare	 @adult varchar(20) = json_value(@json_request,'$.adults')
declare	 @chidrenages varchar(100) = json_value(@json_request,'$.childrenAges')
declare	 @min_price varchar(100) = json_value(@json_request,'$.min_price')
declare	  @max_price varchar(100) = json_value(@json_request,'$.max_price')
-- @yaid объявлен в update_hotel_select (BIGINT); в URL не используется
set @latitude = json_value(@json_request,'$.latitude')
set @longitude = json_value(@json_request,'$.longitude')
	
	       declare @LastResultCode int
			Declare @Object as Int;
			DECLARE @tvResponse TABLE (Response nvarchar(MAX));
	DELETE FROM @tvResponse;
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
 
  
	
             if isjson(@response) = 1

	   begin

          
		  insert into @table_ (hotel_id) 
		    select
		  json_value(value,'$.hotel_id') 
			 from openjson(@response)  
			where cast(json_value(value,'$.hotel_id') as bigint)
			
			not in (select hotel_id from @table_)
	 
  
 -------------UPDATE------------------@@@@@
				
      update  @table_
 
				set    
				 tb_temp.price = tb.price_new,
			 	 date_ = getdate(),
                 images  = replace(tb.images,'%s','L'), 
				 images_all = tb.images_all,
				  --gallery = replace(stuff (( select top 5 ' <li class="glide__slide"><img class="thumbnail blazy"  src="/blank.gif" data-src="'+  json_value( value ,'$.url_template')+'" alt="img"> </li>'  from openjson( tb.images_all ) 	
      -- for xml path(''), type ).value('.', 'varchar(max)'), 1, 1, ''),'%s','L') ,
				 url_ = tb.url_,
				 latitude = tb.latitude,
				 longitude = tb.longitude,
				 hotel_name = tb.hotel_name,
				 stars = tb.stars,
				 [address] = tb.[address],
				 city = tb.city,
				 point = geography::STGeomFromText(N'POINT('+cast(tb.longitude as varchar(100))+' '+cast(tb.latitude as varchar(100))+')', 4326) ,
				 currency = tb.currency,
				 type_hotel = tb.type_hotel,
				 meal_type = tb.meal_type,
				 cancellation =tb.cancellation
				from 
				
				@table_  as tb_temp  inner join

				openjson(  @response )  
                           
				WITH  (  
				  hotel_id bigint  '$.hotel_id'   ,
				  price_new int '$.price',
				  images varchar(500)   '$.images',
				  images_all varchar(max)   '$.images_all',
				  url_  varchar(500)  '$.url_' ,

				 latitude   varchar(200) '$.latitude',
				 longitude   varchar(200) '$.longitude',
				 hotel_name  varchar(500)  '$.hotel_name',
				 stars   varchar(500)  '$.stars',
				 [address]   varchar(500)  '$.address',
				 city   varchar(500)  '$.city',
				 currency varchar(50) '$.currency',
				 type_hotel varchar(100) '$.type_hotel',
				 meal_type varchar(100) '$.meal_type',
				cancellation varchar(500) '$.cancellation'
			   ) as tb

				on tb.hotel_id = tb_temp.hotel_id

		 end


  

            FETCH NEXT FROM contact_cursor INTO @id;
        END  
        CLOSE contact_cursor;  
        DEALLOCATE contact_cursor;

        -- 3. ПЕРЕНОС ИЗ ВРЕМЕННОЙ ТАБЛИЦЫ В ОСНОВНУЮ (Hotels_Select)
        INSERT INTO hotels_ru.dbo.hotels_select (yaid, hotel_id) 
        SELECT @yaid, hotel_id FROM @table_ 
        WHERE hotel_id NOT IN (SELECT hotel_id FROM hotels_ru.dbo.hotels_select);

        UPDATE h
        SET h.price = t.price, h.date_ = GETDATE(), h.images = t.images, h.hotel_name = t.hotel_name
        FROM hotels_ru.dbo.hotels_select h
        INNER JOIN @table_ t ON h.hotel_id = t.hotel_id;

        -- Очистка временной таблицы перед следующим городом
        DELETE FROM @table_;

        FETCH NEXT FROM contact_city INTO @city_id;
    END 

    CLOSE contact_city;  
    DEALLOCATE contact_city;
END
GO
