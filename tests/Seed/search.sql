-- Full-text search
CREATE SCHEMA search;
CREATE TEXT SEARCH DICTIONARY search.numbers (TEMPLATE = extensions.intdict_template, MAXLEN = 4, REJECTLONG = true);
CREATE TEXT SEARCH DICTIONARY search.stem (TEMPLATE = snowball, LANGUAGE = english, STOPWORDS = english);
CREATE TEXT SEARCH CONFIGURATION search.english_unaccent (COPY = pg_catalog.english);
ALTER TEXT SEARCH CONFIGURATION search.english_unaccent
    ALTER MAPPING FOR hword, hword_part, word WITH extensions.unaccent, search.stem;
ALTER TEXT SEARCH CONFIGURATION search.english_unaccent ALTER MAPPING FOR int, uint WITH search.numbers;
COMMENT ON TEXT SEARCH CONFIGURATION search.english_unaccent IS 'English, ignoring accents';

CREATE TABLE search.article (
    id integer PRIMARY KEY,
    title text NOT NULL,
    body text NOT NULL,
    document tsvector GENERATED ALWAYS AS (
        setweight(to_tsvector('search.english_unaccent'::regconfig, title), 'A') ||
        setweight(to_tsvector('search.english_unaccent'::regconfig, body), 'B')) STORED,
    query tsquery
);
INSERT INTO search.article (id, title, body, query)
SELECT i, 'Café number ' || i, 'The quick brown foxes jumped over ' || i || ' lazy dogs. It''s a résumé', to_tsquery('english', 'fox & !cat | dog:*A <-> lazy')
FROM generate_series(1, 200) i;

CREATE INDEX article_gin ON search.article USING gin (document);
CREATE INDEX article_gist ON search.article USING gist (document);
\if :has_rum
    CREATE INDEX article_rum ON search.article USING rum (document extensions.rum_tsvector_ops);
\endif
CREATE INDEX article_trigram ON search.article USING gin (title extensions.gin_trgm_ops);
CREATE INDEX article_trigram_gist ON search.article USING gist (body extensions.gist_trgm_ops(siglen = 32));
CREATE INDEX article_expression ON search.article USING gin (to_tsvector('simple', title || ' ' || body));
