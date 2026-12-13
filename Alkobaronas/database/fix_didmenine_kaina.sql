-- Run this ONLY if /Employee/DbCheck reports "prekeHasDidmenineKaina": false
-- (your alkobaronas.sql creates `preke` without this column, but HomeProviderController and the
-- Employee page both read/write it). It does not touch existing rows.
USE alkobaronas;
ALTER TABLE preke
  ADD COLUMN didmenine_kaina DECIMAL(10,2) NOT NULL DEFAULT 0.00 AFTER kaina;
