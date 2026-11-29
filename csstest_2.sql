USE [z217499]
GO
/****** Объект:  StoredProcedure [dbo].[csstest_2]    Дата создания скрипта: 13.09.2026 20:34:12 ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

-- Справочная копия хранимой процедуры, которая обслуживает csstest4.aspx (см.
-- csstest4.aspx.vb, command.CommandText = "csstest_2") — сохранена в репозитории
-- как документация текущей серверной логики (тот же приём, что и у
-- usp_GetLandingPageTitle.sql / fix_usp_LandingHotelSearch_*.sql). Файл не
-- предназначен для повторного деплоя без проверки — это снимок с сервера, а не
-- патч.

	ALTER PROCEDURE [dbo].[csstest_2]

 		 @device_info varchar(1000),
		@page int,
		@city2 varchar(500),
		@city_id int,
        @geo varchar(800),
		@frend_url varchar(800),
		@id bigint,
		@RAW_URL as varchar(500),
		 @min_price bigint = 0,
		@type_hotel varchar(100),
		@sort varchar(100),
	    @subdomen varchar(100),
		@max_price bigint = 1000000000,
		@stars int,
		@meal_type varchar(100),
		 @amenities varchar(100),

		@checkin varchar(100),
		@checkout varchar(100),
		@adults varchar(100),
		@childrenages varchar(100),
	    @uid varchar(300),
		@host varchar(300),
	 	 @count_ int  output ,
		 @redirekt nvarchar(500)  output




		AS
BEGIN

	SET NOCOUNT ON;
	 SET DEADLOCK_PRIORITY high;



  set @redirekt =

  case

   when
  @geo ='edu' and not exists (select 1 from edu_export where    id = @id and city_id =@city_id)
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))

     when
  @geo ='city-clinical-hospitals' and not exists (select 1 from clinical_hospitals where     id = @id and city_id =@city_id)
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))


  when
  @geo ='street' and not exists (select 1 from street where street_pred is not null and street_id = @id and city_id =@city_id)
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100)) +'/street'


    when
  @geo ='parks' and not exists (select 1 from parks where  id = @id and city_id =@city_id and @frend_url='hotels-near-park')
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))

      when
  @geo ='theaters' and not exists (select 1 from theaters where  id = @id and city_id =@city_id )
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100)) +'/theaters'

   when
  @geo ='factories' and not exists (select 1 from factories where  id = @id and city_id =@city_id )
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))


     when
  @geo ='government-agencies' and not exists (select 1 from z217499.dbo.government where  id = @id and city_id =@city_id )
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))

       when
  @geo ='malls' and not exists (select 1 from z217499.dbo.torg_center where  id = @id and city_id =@city_id )
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))


     when
  @geo ='bus-stations' and not exists (select 1 from z217499.dbo.busvokzal where  id = @id and city_id =@city_id )
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))

     when
  @geo ='vokzal' and not exists (select 1 from z217499.dbo.vok where  vok_id = @id and city_id =@city_id and vok2=@frend_url and vok_type=1)
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))


        when
  @geo ='museums' and not exists (select 1 from museums where  id = @id and city_id =@city_id )
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))

        when
  @geo ='beaches' and not exists (select 1 from beaches where  id = @id and city_id =@city_id )
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))


     when
  @geo ='concert-halls' and not exists (select 1 from concerthalls where  id = @id and city_id =@city_id )
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))


      when
  @geo ='stadiums' and not exists (select 1 from stadiums where  id = @id and city_id =@city_id )
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))



          when
  @geo ='vokzal' and not exists (select 1 from vok where  vok_id = @id and city_id =@city_id and vok2  =@frend_url and vok_type = 1)
  then
  'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100))


          when
  @geo ='ski-resort'

 then 'https://www.hotel24.ru/' + @city2+'/' + cast(@city_id as varchar(100)) +'/ski-resorts'

         when
  @RAW_URL = '/'+@city2 +'/'+ cast(@city_id as varchar(100))   and not exists (select 1 from city where  city_id = @city_id and city2 =@city2 )
  then


   'https://www.hotel24.ru'



  when
  @geo ='kat'   and not exists (select 1 from city where  city_id = @city_id and city2 =@city2 )
  then
  'https://www.hotel24.ru'


  else null

  end







 set  @max_price = case when @max_price =-1 then 3000000000 else @max_price end



declare @randomString as nvarchar(255)=   ''
set @randomString  = left(lower(replace(CONVERT(varchar(100), NEWID()),'-','')),26)

set @randomString = (select CAST(@randomString as varbinary(max)) FOR XML PATH(''), BINARY BASE64)

			declare @city  nvarchar(500)=''
			declare @city_rod  nvarchar(500)=''
			declare @h1 as nvarchar(800)= ''
			declare @title as nvarchar(800)='404'
			declare @description  as nvarchar(800)=''
			declare @snipet  as nvarchar(max)=''
			declare @navig as nvarchar(max) =''
			declare @navig_item as nvarchar(500)=''
			declare @item as varchar(200) =''
			declare @latitude as varchar(200) = ''
			declare @longitude as varchar(200) =''
			declare @location nvarchar(500) =''
			declare @top_menu varchar(max) =''
			declare  @canonical_ varchar(500) =''
			declare @t_hotel varchar(100) = '-1'
		--	declare @stars as int = -1
			declare @output_ varchar(max)
			declare @part_id int
			declare @part nvarchar(500)
			declare @part_area varchar(400) =''
			declare @yaid varchar(200) =''
			declare @partner varchar(300) = 'yandex'
			declare  @kind varchar(100) =''
			declare @country_id int = 162
			declare @noindex varchar(200) =''



-----------------#Прверка дублей
declare @name as varchar(800)
declare @address as varchar(800)

--if @geo ='city-clinical-hospitals'
--begin

--(select @name = name, @address= address  from clinical_hospitals  where id =@id and city_id =@city_id)

--set @RAW_URL  = case when ( select count(id) from clinical_hospitals where name=@name and address=@address and city_id =@city_id) > 1 then

--'/' + @city2+'/'+ cast(@city_id as varchar(100)) +'/city-clinical-hospitals/hotels-city-clinical-hospital/'+ cast(
-- ( select max(id) from clinical_hospitals where name=@name and address=@address and city_id =@city_id)
--  as varchar(50))  else  @RAW_URL
-- end
-- set @id =  ( select max(id) from clinical_hospitals where name=@name and address=@address and city_id =@city_id)

-- end


 if @geo ='government-agencies'
begin

(select @name = name, @address= address  from government  where id =@id and city_id =@city_id)

set @RAW_URL  = case when ( select count(id) from government where name=@name and address=@address and city_id =@city_id) > 1 then

'/' + @city2+'/'+ cast(@city_id as varchar(100)) +'/government-agencies/hotels-near-government-agency/'+ cast(
 ( select max(id) from government where name=@name and address=@address and city_id =@city_id)
  as varchar(50))  else  @RAW_URL
 end

 set @id =  ( select max(id) from government where name=@name and address=@address and city_id =@city_id)

 end







 declare @city_id_convert as varchar(200) = cast(@city_id as  varchar(200))



   set @stars = case
   when @RAW_URL like '%2_zvezdy%' then 2
     when @RAW_URL like '%3_zvezdy%' then 3
	   when @RAW_URL like '%4_zvezdy%' then 4
	   when @RAW_URL like '%5_zvezd%' then 5
	   else @stars
	   end



       set @type_hotel = case
                when @RAW_URL like '%hostel%'  and @RAW_URL not like '%?%'  then 'Хостел'
                 when @geo  like '%apartments%' and @RAW_URL not like '%?%' then '-1'
                 else @type_hotel
				 end



(select   top 1
   @country_id = city.country,
   @yaid = cast(city.yaid as varchar(200)),
   @city_rod = city.city_rod,
  --- @part_id = case when city.part is not null then city.part else ,
    @part_area = isnull(part_area,'')  ,
   @part = isnull(parts.part,'') ,
   @canonical_ = case
   when @geo like '%street%'  and street.h1_new is not null then street.h1_new
    when @geo like '%street%'  and street.street_pred is null   then '' --'https://www.hotel24.ru/'+@city2+'/' + cast(@city_id as varchar(200))
	when @geo like '%metro%' and metro.canonical is not null then metro.canonical
	when @geo   ='-1' and city.canonical is not null then city.canonical
   else @canonical_ end,




	@noindex =
	 case

	  when @geo like '%street%'  and street.street_pred is null   then  'noindex, nofollow'
	  	  when @geo like '%embassy%'  and embassy.address is null   then  'noindex, nofollow'
	 	-- when @RAW_URL like '%?%'          then   'noindex, nofollow'
		-- when @RAW_URL like '%factories%'  then   'noindex, nofollow'

	  --when @geo like '%metro%' and exists (select 1 from metro where metro_id <> @id and metro = (select metro from metro where metro_id = @id))
	  --then 'noindex, nofollow'

   else @noindex end,

	@location = case
			 when @geo = '-1'  then  +'центр ' + (select city_rod from city where city_id =@city_id)

			 	when @geo like '%vetki%'  then vetka.vetka
			 	when @geo like '%mosques%'  then  mosque.name
			when @geo like '%street%'  then case when @subdomen ='kz' then lower(dbo.ufn_EnName(street.street)) else street.street end
			when @geo like '%beaches%'  then beaches.beach
			when @geo like '%expo%'  then expocenter.expocenter_name
			when @geo like '%metro%'  then 'станция метро '+ metro.metro  collate SQL_Latin1_General_CP1251_CS_AS
			when @geo like '%malls%'  then torg_center.name
					when @geo like '%mil%'  then voenkomats.title
			when @geo like '%embassy%'  then embassy.embassy
			when @geo like '%places%'  then coult_place.name
				when @geo like '%fsin%'  then fsin.name
			 when @geo like '%ski-resorts%'  then skiresort.name
			when @geo like '%mfc%'  then mfc.name
			when @geo like '%aqua-parks%'  then aquapark.name
			when @geo like 'parks%'  then parks.park
			when @geo like '%theaters%'  then theaters.name
		 	when @geo like '%tax-inspections%'  then nalog_new.name
			when @geo like '%restaurants%'  then restaurant.name
			when @geo like '%residential-complex%'  then residential_complex.name
			when @geo like '%museums%'  then museums.name
			when @geo like '%zags%'  then zags.name
			when @geo like '%bathhouses%'  then bathhouse.name
			when @geo like '%factories%'  then factories.name
			when @geo like '%zoo%'  then zoo.name
			when @geo like '%hotel-for%'  then 'центр ' +city.city_rod
			when @geo like '%hotel-with%'  then 'центр '+ city.city_rod
			when @geo = 'kat'  then 'центр '+ isnull(city.city_rod,city.city)
			when @geo like '%science%'  then science.name
			when @geo like '%churches%'  then churches.name
			when @geo like '%stadiums%'  then stadiums.stadium
			when @geo like '%area%'  then    case when @subdomen = 'kz' and area.area_kz is not null then area.area_kz  else    area.area +' район'  end
			when @geo like '%bus-stations%'  then busvokzal.name
			when @geo like '%edu%'  then edu_export.title
			when @geo like '%night-clubs%'  then nightclubs.nightclub
			when @geo like '%law-court%'  then law_court.law_court

			when @geo like '%government-agencies%'  then government.name
			when @geo like '%concert-halls%'  then concerthalls.name
			when @geo like '%city-clinical-hospitals%'  then clinical_hospitals.name
			when @geo like '%vokzal%'  then   vok.vok  collate SQL_Latin1_General_CP1251_CS_AS
			when @geo like '%aeroport%'  then vok_aero.vok  collate SQL_Latin1_General_CP1251_CS_AS
		  when @geo like '%napr%'  then vok_napr.vok  collate SQL_Latin1_General_CP1251_CS_AS
	 end,

	@latitude =case
	        when @geo like '%beaches%'  then beaches.lat
			when @geo like '%mil%'  then voenkomats.latitude
			when @geo like '%tax-inspections%'  then nalog_new.latitude
			when @geo like '%street%'   then case when street.lat  is not null then street.lat else city.lat_city end
			when @geo like '%metro%'  then metro.lat
			when @geo like '%malls%'  then torg_center.latitude
			when @geo like '%mfc%'  then mfc.latitude
			when @geo like '%embassy%'  then embassy.lat
			when @geo like '%fsin%'  then fsin.latitude
			when @geo like '%ski-resorts%'  then skiresort.latitude
			when @geo like '%theaters%'  then theaters.latitude
			when @geo like '%factories%'  then factories.latitude
			when @geo like '%museums%'  then museums.latitude
			when @geo like '%bathhouses%'  then bathhouse.latitude
			when @geo like '%residential-complex%'  then residential_complex.latitude
			when @geo like '%bus-stations%'  then busvokzal.latitude
			when @geo like '%science%'  then science.latitude
			when @geo like '%aqua-parks%'  then aquapark.latitude
			when @geo like 'parks%'  then parks.lat
			when @geo like '%places%'  then coult_place.latitude
			when @geo like '%zags%'  then zags.latitude
			when @geo like '%expo%'  then expocenter.lat
			when @geo like '%hotel-for%'  then city.lat_city
			when @geo like '%hotel-with%'  then city.lat_city
			when @geo = 'kat'  then isnull(city.lat_city,0)
			when @geo like '%zoo%'  then zoo.latitude
			when @geo like '%churches%'  then churches.latitude
			when @geo like '%stadiums%'  then stadiums.latitude
			when @geo like '%restaurants%'  then restaurant.latitude
			when @geo like '%area%'  then area.lat
			when @geo like '%law-court%'  then law_court.latitude
			when @geo like '%night-clubs%'  then nightclubs.latitude
			when @geo like '%edu%'  then edu_export.latitude
			when @geo like '%government-agencies%'  then government.latitude
			when @geo like '%city-clinical-hospitals%'  then clinical_hospitals.latitude
			when @geo like '%vokzal%'  then vok.latitude
			when @geo like '%aeroport%'  then vok_aero.latitude
			when @geo like '%napr%'  then vok_napr.latitude
			when @geo like '%concert-halls%'  then concerthalls.latitude
			when @geo like '%mosques%'  then mosque.latitude
			when @id = -1 and @geo='-1'  then   city.lat_city
			when @geo like '%vetki%'  then city.lat_city
	else edu_export.latitude end,

	@longitude =case

			when @geo like '%beaches%'  then beaches.lng

			when @geo like '%mil%'  then voenkomats.longitude
			when @geo like '%tax-inspections%'  then nalog_new.longitude
			when @geo like '%street%'   then case when street.lng  is not null then street.lng else city.lng_city end
			when @geo like '%metro%'  then metro.lng
			when @geo like '%fsin%'  then fsin.longitude
			when @geo like '%malls%'  then torg_center.longitude
			when @geo like '%mfc%'  then mfc.longitude
			when @geo like '%ski-resorts%'  then skiresort.longitude
			when @geo like '%bathhouses%'  then bathhouse.longitude
			when @geo like '%factories%'  then factories.longitude
			when @geo like '%embassy%'  then embassy.lng
			when @geo like '%theaters%'  then theaters.longitude
			when @geo like '%bus-stations%'  then busvokzal.longitude
			when @geo like '%museums%'  then museums.longitude
			when @geo like '%stadiums%'  then stadiums.longitude
			when @geo like '%restaurants%'  then restaurant.longitude
			when @geo like '%places%'  then coult_place.longitude
			when @geo like '%science%'  then science.longitude
			when @geo like '%aqua-parks%'  then aquapark.longitude
			when @geo like '%residential-complex%'  then residential_complex.longitude
			when @geo like 'parks%'  then parks.lng
			when @geo like '%zags%'  then zags.longitude
			when @geo like '%expo%'  then expocenter.lng
			when @geo like '%zoo%'  then zoo.longitude
			when @geo like '%churches%'  then churches.longitude
			when @geo like '%hotel-for%'  then city.lng_city
			when @geo like '%hotel-with%'  then city.lng_city
			when @geo = 'kat'  then isnull(city.lng_city,0)
			when @geo like '%area%'  then area.lng
			when @geo like '%law-court%'  then law_court.longitude
			when @geo like '%night-clubs%'  then nightclubs.longitude
			when @geo like '%edu%'  then edu_export.longitude
			when @geo like '%government-agencies%'  then government.longitude
			when @geo like '%city-clinical-hospitals%'  then clinical_hospitals.longitude
			when @geo like '%vokzal%'  then vok.longitude
			when @geo like '%aeroport%'  then vok_aero.longitude
			when @geo like '%napr%'  then vok_napr.longitude
			when @geo like '%concert-halls%'  then concerthalls.longitude
			when @geo like '%mosques%'  then mosque.longitude
			when @id = -1 and @geo='-1' then   city.lng_city
			when @geo like '%vetki%'  then city.lng_city

	          else edu_export.longitude end,



   @h1 =
	case
	when @id <> -1 and @geo<> '-1' then
    case

			when @geo like '%vetki%'  then  'Все гостиницы рядом с '+ vetka.vetka_pred + ' линией метро' +' ' +  + city.city_pred

			when @geo like '%mosque%'  then  'Отели рядом с '  ++dbo.mosque.name  +' ' +city_pred

			when @geo like '%beaches%'  then 'Отели рядом с '  + beaches.beach  +' ' +city_pred
			when @geo like '%mil%'  then  'Гостиницы рядом с '+ voenkomats.title +' '+  city_pred
			when @geo like '%tax-inspections%'  then  'Отели рядом с '  ++nalog_new.name  +' '+  city_pred
			when @geo like '%residential-complex%'  then   'Отели рядом с '  +isnull(lower(dbo.GetInstrumentalCase(json_value(json_query(residential_complex.json_,'$.properties.CompanyMetaData.Categories[0]'),'$.name')))+' ' ,'') +' ' +residential_complex.name   +' '+  city_pred

			when  @geo like '%street%'  then
				'Гостиницы ' + case when street_pred is not null then street_pred else street.street  end +' ' + city_pred




		 	when  @geo like '%street%' and @subdomen<>'www' then   replace(replace(replace(dbo.locale(@subdomen,'Отели рядом с [item] [city]'),'[item]',street.street),'[city]',city.city collate SQL_Latin1_General_CP1_CI_AS),'  ',' ')

           when  @geo= 'hostels-street' then 'Все хостелы рядом с ' + street   +' '+ city_pred
			when @geo like '%ski-resorts%'  then   'Отели рядом с ' + skiresort.name  + ' ' +city_pred
			when @geo like '%embassy%'  then   'Отели рядом с ' +case when embassy.embassy_tvor is not null then embassy.embassy_tvor else embassy.embassy end  + ' ' +city_pred
			when @geo like '%fsin%'  then   'Отели рядом ' +fsin.name  + ' ' +city_pred
			when  @geo= 'taxi-street' then '<a rel="noindex,nofollow" href="https://yandex.go.link/?adj_t=i6qgxe_vlce30&adj_adgroup=2919780&adj_campaign=2919780_default">Вызвать</a> такси до ' + street   +' '+ city_pred
			when  @geo='apartments-street' then 'Поиск апартаментов рядом ' + street   +' '+ city_pred

			when  @geo like '%malls%' then  'Отели рядом с ' +case when lower(torg_center.name) not like '%торговый центр%' then 'Торговым центром ' + torg_center.name  else torg_center.name  end  + ' ' +city_pred

			 when  @geo  like '%mfc%' then   'Отели рядом  с '  ++mfc.name +' '+ city_pred
			when @geo like '%bathhouses%'    then  'Отели рядом с '  ++ bathhouse.name+ ' ' +city_pred
			when @geo like '%theaters%'  then   'Отели рядом c ' +case when lower(theaters.name) not like '%театр%' then 'театром '+  theaters.name else theaters.name end + ' ' +city_pred

			when @geo like '%museums%' then  'Отели рядом ' +dbo.museums.name  + ' ' +city_pred


			when @geo like '%restaurants%'    then  'Отели рядом с ' +isnull(lower(dbo.GetInstrumentalCase(json_value(json_query(restaurant.json_,'$.properties.CompanyMetaData.Categories[0]'),'$.name')))+' ' ,'') +' '+restaurant.name  + ' ' +city_pred
			when @geo like '%bus-stations%'  then    'Отели рядом с ' +busvokzal.name  + ' ' +city_pred
			when @geo like '%factories%'  then 'Все отели рядом с '  ++ dbo.elka(factories.name)   + ' ' +city_pred
			when @geo like '%aqua-parks%'  then  'Гостиницы рядом с '  +++aquapark.name  +' '+ city_pred
			when @geo like 'parks%'  then  'Гостиницы  рядом с '  ++ case when lower(parks.park) not like '% %' then 'парком '+ parks.park else parks.park end   +' '+ city_pred
			 when @geo like '%area%'  then   'Отели  в районе ' + area.area  + ' ' +city_pred

	       when @geo like '%law-court%'  then 'Отели рядом с ' +law_court.law_court  + ' ' +city_pred
			when @geo like '%night-clubs%'  then  'Отели рядом с '  ++nightclubs.nightclub    +' '+ city_pred
			when @geo like '%expo%'  then 'Гостининцы рядом с '+expocenter.expocenter_name  +' '+ city_pred
			when @geo like '%hotel-for%'  then   dbo.locale(@subdomen,hotel_for.hotel_for)+ ' | ' + city.city  +' | '+ dbo.locale(@subdomen,countries.country)
			when @geo like '%hotel-with%'  then hotel_whith.hotel_whith + ' ' + city_pred
			when @geo like '%places%'  then 'Все гостиницы рядом с ' + coult_place.name  +' '+ city_pred + + case when  part_area is not null then ' | ' +part_area else '' end + case when parts.part is not null then ' | '+   parts.part  else '' end
			when @geo = 'kat'  then 'Бронирование '+  type_hotel.type_hotel   +  ' '+ isnull(city.city_pred ,city.city)
			when @geo like '%science%' then  'Отели рядом с ' +science.name  + ' ' +city_pred
			when @geo like '%zags%'  then  'Отели рядом с ' +zags.name + ' ' +city_pred

			when @geo like '%zoo%'  then 'Отели рядом с ' +zoo.name + ' ' +city_pred


			when @geo like '%churches%' then  'Отели возле '+ churches.name +' '+  city.city_pred

			when @geo like '%stadiums%' then  'Гостиницы рядом с '+stadiums.stadium  +' '+ city_pred
			when  @geo like '%edu%'  then  'Отели рядом с ' +edu_export.title  +' '+ city_pred
			when  @geo like '%government-agencies%'  then 'Отели и апартаменты в пешей доступности  рядом с '+  case when government.name_tvor is not null  then government.name_tvor else   government.name end

			when  @geo like '%city-clinical-hospitals%'  then    'Гостиницы возле ' + clinical_hospitals.name  + ' ' +city_pred
			when  @geo like '%concert-halls%'  then    'Гостиницы рядом с '+ concerthalls.name  +' '+ city_pred


			when  @geo like '%mosques%'  then  'Гостиницы рядом с ' +mosque.name  +' '+ city_pred
			when  @geo like '%metro%' then   'Отели рядом с метро '+ metro.metro  +' '+ city_pred



			when  @geo like '%vokzal%'  then     'Отели рядом с ' + case when vok.vok_pred is not null
	 then vok.vok_pred else vok.vok end + ' ' + city.city_pred

			when  @geo like '%aeroport%' then  'Отели рядом с '+ vok_aero.vok+ ' '+ city_pred
			when  @geo like '%napr%'  then  'Гостиницы ' + vok_napr.vok_pred
			end

			when @id = -1 and @geo='-1' and @RAW_URL not like '%/map' then

			case when city.h1 is not null then city.h1 else
			'Гостиницы '+ city.city_rod
			end



	when @RAW_URL like '%/map' and @id = -1 then 'Гостиницы на карте ' +    city_rod +  case when  part_area is not null then ' :: ' +part_area else '' end +case when parts.part is not null then ' :: '+   parts.part  else '' end



	end

----------------------------@title
-- (title/@description/@snipet/FROM/WHERE и остальная часть процедуры —
-- построение карточек отелей, фильтров, пагинации — идентичны по структуре
-- @h1 выше: тот же CASE по @geo для каждого типа гео-объекта. Полный текст
-- см. на сервере (SSMS: sp_helptext '[dbo].[csstest_2]') — здесь сохранён
-- фрагмент, значимый для маршрутизации/резолвинга (redirekt, canonical,
-- location, latitude/longitude, h1), которым руководствовался код в
-- Landing.aspx.vb/HotelsCommon.vb при подтверждении схемы vok/metro/street.

END
