-- Modify "ttc_path" table
ALTER TABLE "ttc_path" ADD COLUMN "first_approach_window_name" character varying(100) NULL, ADD CONSTRAINT "ttc_path_first_approach_window_name_fkey" FOREIGN KEY ("first_approach_window_name") REFERENCES "ttc_window" ("name") ON UPDATE NO ACTION ON DELETE NO ACTION;
