window.downloadImageFromBase64 = function (base64Data, filename, mimeType) {
    try {
        const byteCharacters = atob(base64Data);
        const byteNumbers = new Array(byteCharacters.length);

        for (let i = 0; i < byteCharacters.length; i++) {
            byteNumbers[i] = byteCharacters.charCodeAt(i);
        }

        const byteArray = new Uint8Array(byteNumbers);
        const blob = new Blob([byteArray], { type: mimeType });
        const blobUrl = window.URL.createObjectURL(blob);

        const link = document.createElement('a');
        link.href = blobUrl;
        link.download = filename || 'download.jpg';
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);

        window.URL.revokeObjectURL(blobUrl);
    } catch (error) {
        console.error('Erro ao baixar imagem:', error);
    }
};

window.scrollToActiveThumbnail = function (index) {
    try {
        const container = document.querySelector('.thumbnails-strip');
        const thumbnails = container?.querySelectorAll('.thumbnail-wrapper');

        if (thumbnails && thumbnails[index]) {
            const thumbnail = thumbnails[index];
            const containerRect = container.parentElement.getBoundingClientRect();
            const thumbnailRect = thumbnail.getBoundingClientRect();

            const scrollLeft = thumbnail.offsetLeft - (containerRect.width / 2) + (thumbnailRect.width / 2);

            container.parentElement.scrollTo({
                left: scrollLeft,
                behavior: 'smooth'
            });
        }
    } catch (error) {
        console.error('Erro ao rolar para miniatura:', error);
    }
};

window.initTouchZoom = function () {
    let initialDistance = 0;
    let currentZoom = 1;

    const imageWrapper = document.querySelector('.image-wrapper');

    if (imageWrapper) {
        imageWrapper.addEventListener('touchstart', function (e) {
            if (e.touches.length === 2) {
                e.preventDefault();
                initialDistance = getDistance(e.touches[0], e.touches[1]);
            }
        });

        imageWrapper.addEventListener('touchmove', function (e) {
            if (e.touches.length === 2) {
                e.preventDefault();
                const currentDistance = getDistance(e.touches[0], e.touches[1]);
                const scale = currentDistance / initialDistance;
                currentZoom = Math.min(Math.max(1, currentZoom * scale), 5);
                imageWrapper.style.transform = `scale(${currentZoom})`;
            }
        });

        imageWrapper.addEventListener('touchend', function (e) {
            if (e.touches.length < 2) {
                initialDistance = 0;
            }
        });
    }

    function getDistance(touch1, touch2) {
        const dx = touch1.clientX - touch2.clientX;
        const dy = touch1.clientY - touch2.clientY;
        return Math.sqrt(dx * dx + dy * dy);
    }
};

// Suporte para navegação por teclado
window.initKeyboardNavigation = function (dotNetHelper) {
    document.addEventListener('keydown', function (e) {
        switch (e.key) {
            case 'ArrowLeft':
                e.preventDefault();
                dotNetHelper.invokeMethodAsync('Previous');
                break;
            case 'ArrowRight':
                e.preventDefault();
                dotNetHelper.invokeMethodAsync('Next');
                break;
            case 'Escape':
                e.preventDefault();
                dotNetHelper.invokeMethodAsync('Close');
                break;
            case '+':
            case '=':
                if (e.ctrlKey || e.metaKey) {
                    e.preventDefault();
                    dotNetHelper.invokeMethodAsync('ZoomIn');
                }
                break;
            case '-':
                if (e.ctrlKey || e.metaKey) {
                    e.preventDefault();
                    dotNetHelper.invokeMethodAsync('ZoomOut');
                }
                break;
        }
    });
};
