<?php
// Flota Cosmos - Webmail (Roundcube) del dominio correotecnoweb.com. Perfil "correo".
// La imagen carga todos los *.php de /var/roundcube/config después de su configuración base.

$config['product_name'] = 'Correo Tecnoweb';
$config['skin'] = 'elastic';
$config['language'] = 'es_ES';
$config['timezone'] = 'America/La_Paz';
$config['date_format'] = 'd/m/Y';
$config['time_format'] = 'H:i';

// Se entra con "pasajero1" o con "pasajero1@correotecnoweb.com".
$config['username_domain'] = 'correotecnoweb.com';
$config['mail_domain'] = 'correotecnoweb.com';
$config['login_autocomplete'] = 2;

// SMTP por el puerto 25 dentro de la red de Docker (el servidor confía en sus redes conectadas):
// sin autenticación ni TLS.
$config['smtp_user'] = '';
$config['smtp_pass'] = '';
$config['smtp_auth_type'] = null;

// Mostrar el HTML de los correos (los de Flota Cosmos son HTML) y las imágenes remotas del dominio.
$config['prefer_html'] = true;
$config['show_images'] = 1;
$config['message_show_email'] = true;
$config['refresh_interval'] = 30;
$config['draft_autosave'] = 0;
$config['support_url'] = '';
