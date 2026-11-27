-- Runs once, the first time the postgres volume is created.
-- Each service owns its own database: the API never reads shipping data and the worker never reads orders.
CREATE DATABASE orders;
CREATE DATABASE shipping;
