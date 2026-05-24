-- Create SavedVacancies table for storing user's favorite vacancies
CREATE TABLE IF NOT EXISTS "SavedVacancies" (
    "Id" SERIAL PRIMARY KEY,
    "ChatId" BIGINT NOT NULL REFERENCES "TelegramUsers"("ChatId") ON DELETE CASCADE,
    "VacancyId" INTEGER NOT NULL REFERENCES "Vacancies"("Id") ON DELETE CASCADE,
    "SavedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    UNIQUE("ChatId", "VacancyId")
);

CREATE INDEX IF NOT EXISTS "idx_saved_vacancies_chatid" ON "SavedVacancies"("ChatId");
CREATE INDEX IF NOT EXISTS "idx_saved_vacancies_vacancyid" ON "SavedVacancies"("VacancyId");

COMMENT ON TABLE "SavedVacancies" IS 'Stores user''s favorite/saved vacancies for later viewing';
