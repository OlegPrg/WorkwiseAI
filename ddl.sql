-- DROP SCHEMA public;

CREATE SCHEMA public AUTHORIZATION pg_database_owner;

COMMENT ON SCHEMA public IS 'standard public schema';

-- DROP SEQUENCE public."BroadcastMessages_Id_seq";

CREATE SEQUENCE public."BroadcastMessages_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."DeduplicationTest_Id_seq";

CREATE SEQUENCE public."DeduplicationTest_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."DictCategories_Id_seq";

CREATE SEQUENCE public."DictCategories_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."DictCities_Id_seq";

CREATE SEQUENCE public."DictCities_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."FbAccounts_Id_seq";

CREATE SEQUENCE public."FbAccounts_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."FbGroups_Id_seq";

CREATE SEQUENCE public."FbGroups_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."JobCategories_Id_seq";

CREATE SEQUENCE public."JobCategories_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."PostMedia_Id_seq";

CREATE SEQUENCE public."PostMedia_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."Professions_Id_seq";

CREATE SEQUENCE public."Professions_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."RawPosts_Id_seq";

CREATE SEQUENCE public."RawPosts_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."Vacancies_Id_seq";

CREATE SEQUENCE public."Vacancies_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;
-- DROP SEQUENCE public."VacancyAlertQueue_Id_seq";

CREATE SEQUENCE public."VacancyAlertQueue_Id_seq"
	INCREMENT BY 1
	MINVALUE 1
	MAXVALUE 2147483647
	START 1
	CACHE 1
	NO CYCLE;-- public."BroadcastMessages" определение

-- Drop table

-- DROP TABLE public."BroadcastMessages";

CREATE TABLE public."BroadcastMessages" (
	"Id" serial4 NOT NULL,
	"MessageText" text NOT NULL,
	CONSTRAINT "BroadcastMessages_pkey" PRIMARY KEY ("Id")
);


-- public."DeduplicationTest" определение

-- Drop table

-- DROP TABLE public."DeduplicationTest";

CREATE TABLE public."DeduplicationTest" (
	"Id" serial4 NOT NULL,
	"RawPostId" int4 NOT NULL,
	"Phone" varchar(20) NULL,
	"ContentHash" varchar(64) NOT NULL,
	"NormalizedText" text NULL,
	"OriginalText" text NULL,
	"CreatedAt" timestamptz DEFAULT CURRENT_TIMESTAMP NULL,
	CONSTRAINT "DeduplicationTest_pkey" PRIMARY KEY ("Id")
);
CREATE UNIQUE INDEX idx_dedup_hash ON public."DeduplicationTest" USING btree ("ContentHash");


-- public."DictCategories" определение

-- Drop table

-- DROP TABLE public."DictCategories";

CREATE TABLE public."DictCategories" (
	"Id" serial4 NOT NULL,
	"Code" varchar(50) NOT NULL,
	"NameRu" varchar(100) NOT NULL,
	"Icon" varchar(50) NULL,
	"Keywords" _text NOT NULL,
	CONSTRAINT "DictCategories_Code_key" UNIQUE ("Code"),
	CONSTRAINT "DictCategories_pkey" PRIMARY KEY ("Id")
);
CREATE INDEX idx_categories_code ON public."DictCategories" USING btree ("Code");


-- public."DictCities" определение

-- Drop table

-- DROP TABLE public."DictCities";

CREATE TABLE public."DictCities" (
	"Id" serial4 NOT NULL,
	"NameEn" varchar(100) NOT NULL,
	"NameRu" varchar(100) NULL,
	"Tags" _text NULL,
	CONSTRAINT "DictCities_pkey" PRIMARY KEY ("Id")
);


-- public."FbAccounts" определение

-- Drop table

-- DROP TABLE public."FbAccounts";

CREATE TABLE public."FbAccounts" (
	"Id" serial4 NOT NULL,
	"Name" varchar(100) NULL,
	"Cookie" text NOT NULL,
	"UserAgent" text DEFAULT 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36'::text NULL,
	"Proxy" varchar(500) NULL,
	"Status" int4 DEFAULT 1 NULL,
	"LastUsedAt" timestamptz NULL,
	"CreatedAt" timestamptz DEFAULT CURRENT_TIMESTAMP NULL,
	"NextRunAt" timestamp DEFAULT CURRENT_TIMESTAMP NULL,
	"LastSuccessAt" timestamptz NULL,
	"ErrorCount" int4 DEFAULT 0 NULL,
	CONSTRAINT "FbAccounts_pkey" PRIMARY KEY ("Id")
);


-- public."JobCategories" определение

-- Drop table

-- DROP TABLE public."JobCategories";

CREATE TABLE public."JobCategories" (
	"Id" serial4 NOT NULL,
	"Name" varchar(100) NOT NULL,
	CONSTRAINT "JobCategories_pkey" PRIMARY KEY ("Id")
);


-- public."PostMedia" определение

-- Drop table

-- DROP TABLE public."PostMedia";

CREATE TABLE public."PostMedia" (
	"Id" serial4 NOT NULL,
	"FbPostId" text NOT NULL,
	"RemoteUrl" text NOT NULL,
	"LocalPath" text NULL,
	"IsProcessed" bool DEFAULT false NULL,
	"OcrResult" text NULL,
	CONSTRAINT "PostMedia_pkey" PRIMARY KEY ("Id")
);


-- public."RawPosts" определение

-- Drop table

-- DROP TABLE public."RawPosts";

CREATE TABLE public."RawPosts" (
	"Id" serial4 NOT NULL,
	"FbPostId" varchar(50) NOT NULL,
	"GroupId" text NOT NULL,
	"AuthorId" varchar(50) NULL,
	"AuthorName" text NULL,
	"RawText" text NULL,
	"PostUrl" text NULL,
	"ImageUrls" _text NULL,
	"IsProcessed" bool DEFAULT false NULL,
	"ProcessingError" text NULL,
	"PostedAt" timestamptz NULL,
	"ScrapedAt" timestamptz DEFAULT CURRENT_TIMESTAMP NULL,
	"Metadata" jsonb NULL,
	"FilterStatus" varchar(50) DEFAULT 'unknown'::character varying NULL, -- Values: unknown, job, seeker, trash, spam, duplicate
	"LocalImagePath" text NULL,
	CONSTRAINT "RawPosts_FbPostId_key" UNIQUE ("FbPostId"),
	CONSTRAINT "RawPosts_pkey" PRIMARY KEY ("Id")
);
CREATE INDEX idx_raw_posts_unprocessed ON public."RawPosts" USING btree ("IsProcessed") WHERE ("IsProcessed" = false);

-- Column comments

COMMENT ON COLUMN public."RawPosts"."FilterStatus" IS 'Values: unknown, job, seeker, trash, spam, duplicate';


-- public."UserSearchProfessions" определение

-- Drop table

-- DROP TABLE public."UserSearchProfessions";

CREATE TABLE public."UserSearchProfessions" (
	"UserId" int8 NOT NULL,
	"ProfessionId" int4 NOT NULL,
	CONSTRAINT "UserSearchProfessions_pkey" PRIMARY KEY ("UserId", "ProfessionId")
);


-- public."Vacancies" определение

-- Drop table

-- DROP TABLE public."Vacancies";

CREATE TABLE public."Vacancies" (
	"Id" serial4 NOT NULL,
	"RawPostId" int4 NOT NULL,
	"CleanText" text NULL,
	"PhoneNumber" varchar(50) NULL,
	"ContentHash" varchar(64) NOT NULL,
	"CreatedAt" timestamptz DEFAULT CURRENT_TIMESTAMP NULL,
	"Title" varchar(255) NULL,
	"City" varchar(100) NULL,
	"JobCategory" varchar(50) NULL,
	"SalaryPerHour" int4 NULL,
	"Currency" varchar(10) DEFAULT 'ILS'::character varying NULL,
	"Schedule" varchar(100) NULL,
	"HebrewLevel" varchar(50) NULL,
	"ContactName" varchar(100) NULL,
	"AiStatus" int4 DEFAULT 0 NULL,
	"PostUrl" text NULL,
	"CategoryId" int4 NULL,
	"ProfessionId" int4 NULL,
	"CityId" int4 NULL,
	CONSTRAINT "Vacancies_RawPostId_key" UNIQUE ("RawPostId"),
	CONSTRAINT "Vacancies_pkey" PRIMARY KEY ("Id")
);
CREATE INDEX idx_vacancies_aistatus ON public."Vacancies" USING btree ("AiStatus");
CREATE UNIQUE INDEX idx_vacancies_hash ON public."Vacancies" USING btree ("ContentHash");


-- public."FbGroups" определение

-- Drop table

-- DROP TABLE public."FbGroups";

CREATE TABLE public."FbGroups" (
	"Id" serial4 NOT NULL,
	"Name" varchar(255) NULL,
	"FbId" varchar(50) NOT NULL,
	"GroupUrl" varchar(255) NULL,
	"AccountId" int4 NULL,
	"Category" varchar(50) NULL,
	"TargetCity" varchar(100) NULL,
	"IsActive" bool DEFAULT true NULL,
	"LastParsedAt" timestamptz NULL,
	"CreatedAt" timestamptz DEFAULT CURRENT_TIMESTAMP NULL,
	"CategoryId" int4 DEFAULT 1 NULL,
	CONSTRAINT "FbGroups_FbId_key" UNIQUE ("FbId"),
	CONSTRAINT "FbGroups_pkey" PRIMARY KEY ("Id"),
	CONSTRAINT fk_fb_groups_account FOREIGN KEY ("AccountId") REFERENCES public."FbAccounts"("Id") ON DELETE SET NULL
);


-- public."Professions" определение

-- Drop table

-- DROP TABLE public."Professions";

CREATE TABLE public."Professions" (
	"Id" serial4 NOT NULL,
	"CategoryId" int4 NOT NULL,
	"Name" varchar(100) NOT NULL,
	CONSTRAINT "Professions_pkey" PRIMARY KEY ("Id"),
	CONSTRAINT fk_category FOREIGN KEY ("CategoryId") REFERENCES public."JobCategories"("Id") ON DELETE CASCADE
);


-- public."TelegramUsers" определение

-- Drop table

-- DROP TABLE public."TelegramUsers";

CREATE TABLE public."TelegramUsers" (
	"ChatId" int8 NOT NULL,
	"FirstName" varchar(100) NOT NULL,
	"LastName" varchar(100) NULL,
	"Username" varchar(100) NULL,
	"Language" varchar(10) DEFAULT 'ru'::character varying NOT NULL,
	"HasPremiumAlerts" bool DEFAULT false NOT NULL,
	"RefCode" varchar(15) NOT NULL,
	"InvitedByRefCode" varchar(15) NULL,
	"CreatedAt" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
	"LastActiveAt" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
	"SearchDepthDays" int4 DEFAULT 7 NOT NULL,
	"IsAlertsEnabled" bool DEFAULT false NOT NULL,
	"TrafficSource" text NULL,
	CONSTRAINT "TelegramUsers_RefCode_key" UNIQUE ("RefCode"),
	CONSTRAINT "TelegramUsers_pkey" PRIMARY KEY ("ChatId"),
	CONSTRAINT fk_user_inviter FOREIGN KEY ("InvitedByRefCode") REFERENCES public."TelegramUsers"("RefCode") ON DELETE SET NULL
);


-- public."UserSearchCategories" определение

-- Drop table

-- DROP TABLE public."UserSearchCategories";

CREATE TABLE public."UserSearchCategories" (
	"ChatId" int8 NOT NULL,
	"CategoryId" int4 NOT NULL,
	CONSTRAINT "UserSearchCategories_pkey" PRIMARY KEY ("ChatId", "CategoryId"),
	CONSTRAINT fk_uscat_category FOREIGN KEY ("CategoryId") REFERENCES public."JobCategories"("Id") ON DELETE CASCADE,
	CONSTRAINT fk_uscat_user FOREIGN KEY ("ChatId") REFERENCES public."TelegramUsers"("ChatId") ON DELETE CASCADE
);


-- public."UserSearchCities" определение

-- Drop table

-- DROP TABLE public."UserSearchCities";

CREATE TABLE public."UserSearchCities" (
	"ChatId" int8 NOT NULL,
	"CityId" int4 NOT NULL,
	CONSTRAINT "UserSearchCities_pkey" PRIMARY KEY ("ChatId", "CityId"),
	CONSTRAINT fk_usc_city FOREIGN KEY ("CityId") REFERENCES public."DictCities"("Id") ON DELETE CASCADE,
	CONSTRAINT fk_usc_user FOREIGN KEY ("ChatId") REFERENCES public."TelegramUsers"("ChatId") ON DELETE CASCADE
);
CREATE INDEX idx_usercities_city ON public."UserSearchCities" USING btree ("CityId");


-- public."UserVacancyNotifications" определение

-- Drop table

-- DROP TABLE public."UserVacancyNotifications";

CREATE TABLE public."UserVacancyNotifications" (
	"ChatId" int8 NOT NULL,
	"VacancyId" int4 NOT NULL,
	"SentAt" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
	CONSTRAINT "PK_UserVacancyNotifications" PRIMARY KEY ("ChatId", "VacancyId"),
	CONSTRAINT fk_uvn_user FOREIGN KEY ("ChatId") REFERENCES public."TelegramUsers"("ChatId") ON DELETE CASCADE,
	CONSTRAINT fk_uvn_vacancy FOREIGN KEY ("VacancyId") REFERENCES public."Vacancies"("Id") ON DELETE CASCADE
);


-- public."VacancyAlertQueue" определение

-- Drop table

-- DROP TABLE public."VacancyAlertQueue";

CREATE TABLE public."VacancyAlertQueue" (
	"Id" serial4 NOT NULL,
	"VacancyId" int4 NOT NULL,
	"CityId" int4 NOT NULL,
	"ProfessionId" int4 NOT NULL,
	"CreatedAt" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
	CONSTRAINT "VacancyAlertQueue_pkey" PRIMARY KEY ("Id"),
	CONSTRAINT fk_queue_vacancy FOREIGN KEY ("VacancyId") REFERENCES public."Vacancies"("Id") ON DELETE CASCADE
);