# Backup do StarChat. Usa a mesma imagem do banco para o pg_dump ter a versão do servidor.
FROM postgres:17-alpine

# tzdata: o horário do backup (BACKUP_TIME) segue o fuso de TZ.
RUN apk add --no-cache tzdata

COPY starchat-backup.sh /usr/local/bin/starchat-backup
# Remove CR caso o arquivo tenha sido salvo com quebras de linha do Windows.
RUN sed -i 's/\r$//' /usr/local/bin/starchat-backup && chmod 755 /usr/local/bin/starchat-backup

ENTRYPOINT ["starchat-backup"]
CMD ["schedule"]
