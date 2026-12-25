const { getDefaultConfig } = require('expo/metro-config');
const path = require('node:path');

// The rules every Otium shares live beside this folder.
const config = getDefaultConfig(__dirname);
config.watchFolders = [path.resolve(__dirname, '../shared')];
module.exports = config;
